using System.Threading.Channels;

namespace SupCraft.Server;

public sealed class JobQueue : BackgroundService
{
    readonly StateStore store;
    readonly ConversionRunner runner;
    readonly MuxRunner? muxRunner;
    readonly JobLog log;
    readonly ILogger<JobQueue> logger;
    readonly object gate = new();
    readonly Channel<string> channel = Channel.CreateUnbounded<string>();
    readonly Dictionary<string, CancellationTokenSource> runs = new(StringComparer.Ordinal);

    public JobQueue(StateStore store, ConversionRunner runner, MuxRunner muxRunner, JobLog log, ILogger<JobQueue> logger)
    {
        this.store = store;
        this.runner = runner;
        this.muxRunner = muxRunner;
        this.log = log;
        this.logger = logger;
    }

    public JobQueue(StateStore store, ConversionRunner runner, JobLog log, ILogger<JobQueue> logger)
        : this(store, runner, null!, log, logger)
    {
    }

    public async Task<JobRecord> EnqueueAsync(JobRecord job)
    {
        lock (gate)
        {
            if (JobKinds.IsMux(job) && job.OverwriteOriginal)
                CheckActiveOverwriteLocked(job.SourcePath, null);
            job.Status = "queued";
            job.Progress = 0;
            job.Error = null;
            job.Outputs = [];
            job.UpdatedAt = DateTimeOffset.Now;
            store.SaveJob(job);
            WriteLog(job.Id, "已加入队列：" + job.SourcePath);
            channel.Writer.TryWrite(job.Id);
        }
        await Task.CompletedTask;
        return job;
    }

    public void EnsureCanEnqueueOverwrite(string sourcePath)
    {
        lock (gate)
        {
            CheckActiveOverwriteLocked(sourcePath, null);
        }
    }

    void CheckActiveOverwriteLocked(string sourcePath, string? ignoreId)
    {
        if (string.IsNullOrWhiteSpace(sourcePath)) return;
        foreach (var active in store.LoadActiveJobs())
        {
            if (!JobKinds.IsMux(active) || !active.OverwriteOriginal) continue;
            if (ignoreId != null && string.Equals(active.Id, ignoreId, StringComparison.Ordinal)) continue;
            if (!string.Equals(active.SourcePath, sourcePath, AppPaths.PathComparison)) continue;
            throw new ApiException("overwrite_duplicate", "该视频已有正在排队或执行的覆盖任务，不能重复覆盖。", "pairs");
        }
    }

    public bool Cancel(string id)
    {
        lock (gate)
        {
            if (runs.TryGetValue(id, out var source))
            {
                try { source.Cancel(); }
                catch (ObjectDisposedException) { return false; }
                catch (Exception) { return true; }
                return true;
            }
            var job = store.LoadJob(id);
            if (job == null || job.Status is not ("queued" or "running")) return false;
            job.Status = "canceled";
            job.Error = "已取消";
            job.UpdatedAt = DateTimeOffset.Now;
            store.SaveJob(job);
            WriteLog(id, "任务已取消。");
            return true;
        }
    }

    public ClearJobsResult ClearFinished()
    {
        lock (gate)
        {
            var removed = store.DeleteTerminalJobs();
            int logFailures = log.DeleteJobs(removed);
            return new ClearJobsResult(removed.Count, logFailures);
        }
    }

    public async Task<JobRecord?> RetryAsync(string id, int? submitterUid = null)
    {
        var job = store.LoadJob(id);
        if (job == null) return null;
        if (job.Status is "queued" or "running")
            throw new ApiException(job.Status == "running" ? "job_running" : "job_active", "任务尚未结束，不能重试。");
        if (job.Status is not ("completed" or "failed" or "canceled"))
            throw new ApiException("job_not_terminal", "只有已结束的任务可以重试。");
        if (JobKinds.IsMux(job) && job.OverwriteOriginal && job.Status == "completed")
            throw new ApiException("overwrite_retry_forbidden", "已完成的覆盖原文件任务不能重试。");
        var clone = new JobRecord
        {
            Id = "job_" + Guid.NewGuid().ToString("N"),
            SourcePath = job.SourcePath,
            OutputDirectory = job.OutputDirectory,
            Kind = JobKinds.Normalize(job.Kind),
            SubtitlePath = job.SubtitlePath,
            MuxLanguage = job.MuxLanguage ?? "zh-Hans",
            OverwriteOriginal = job.OverwriteOriginal,
            SourceLength = job.SourceLength,
            SourceModifiedUtcTicks = job.SourceModifiedUtcTicks,
            FontDirectory = job.FontDirectory,
            SubmitterUid = submitterUid,
            Options = job.Options,
            FontReplacements = job.FontReplacements != null
                ? new Dictionary<string, string>(job.FontReplacements, StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
            Status = "queued",
            Progress = 0,
            Error = null,
            Outputs = [],
            CreatedAt = DateTimeOffset.Now,
            UpdatedAt = DateTimeOffset.Now
        };
        return await EnqueueAsync(clone);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            Recover();
            await foreach (string id in channel.Reader.ReadAllAsync(stoppingToken))
            {
                try
                {
                    await ProcessAsync(id, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Job {JobId} processing error", id);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    void Recover()
    {
        lock (gate)
        {
            foreach (var existing in store.LoadActiveJobs())
            {
                if (existing.Status == "running")
                {
                    existing.Status = "failed";
                    existing.Error = "应用重启，任务被中断。";
                    existing.UpdatedAt = DateTimeOffset.Now;
                    store.SaveJob(existing);
                    WriteLog(existing.Id, existing.Error);
                }
                else if (existing.Status == "queued")
                {
                    channel.Writer.TryWrite(existing.Id);
                }
            }
        }
    }

    async Task ProcessAsync(string id, CancellationToken stoppingToken)
    {
        JobRecord job;
        CancellationTokenSource cts;
        lock (gate)
        {
            var loaded = store.LoadJob(id);
            if (loaded == null || loaded.Status != "queued") return;
            job = loaded;
            cts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            runs[id] = cts;
            job.Status = "running";
            job.Progress = 1;
            job.Error = null;
            job.Outputs = [];
            job.UpdatedAt = DateTimeOffset.Now;
            store.SaveJob(job);
            WriteLog(id, (JobKinds.IsMux(job) ? "开始封装：" : "开始转换：") + job.SourcePath);
        }

        try
        {
            IReadOnlyList<string> outputs;
            try
            {
                if (JobKinds.IsMux(job))
                {
                    if (muxRunner == null) throw new ApiException("mux_unavailable", "封装组件未注册。");
                    outputs = await muxRunner.RunAsync(job, line => WriteLog(id, line), value => ReportProgress(job, value), cts.Token);
                }
                else
                {
                    outputs = await runner.RunAsync(job, line => WriteLog(id, line), value => ReportProgress(job, value), cts.Token);
                }
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested)
            {
                lock (gate)
                {
                    runs.Remove(id);
                    CommitCanceled(job, id);
                }
                return;
            }
            catch (Exception ex)
            {
                bool canceled;
                lock (gate)
                {
                    runs.Remove(id);
                    canceled = cts.IsCancellationRequested;
                    if (canceled) CommitCanceled(job, id);
                    else CommitFailed(job, id, ex.Message);
                }
                if (!canceled) logger.LogWarning(ex, "Job {JobId} failed", id);
                return;
            }

            lock (gate)
            {
                runs.Remove(id);
                CommitCompleted(job, id, outputs);
            }
        }
        finally
        {
            lock (gate)
            {
                if (runs.TryGetValue(id, out var active) && ReferenceEquals(active, cts)) runs.Remove(id);
            }
            cts.Dispose();
        }
    }

    void ReportProgress(JobRecord job, int value)
    {
        lock (gate)
        {
            if (job.Status != "running") return;
            int next = Math.Clamp(value, 0, 100);
            if (next <= job.Progress) return;
            job.Progress = next;
            job.UpdatedAt = DateTimeOffset.Now;
            try { store.SaveJob(job); }
            catch (Exception ex) { logger.LogWarning(ex, "Unable to persist progress for {JobId}", job.Id); }
        }
    }

    void CommitCompleted(JobRecord job, string id, IReadOnlyList<string> outputs)
    {
        job.Status = "completed";
        job.Progress = 100;
        job.Outputs = outputs.ToList();
        job.UpdatedAt = DateTimeOffset.Now;
        store.SaveJob(job);
        WriteLog(id, "完成：" + string.Join("；", outputs));
    }

    void CommitCanceled(JobRecord job, string id)
    {
        job.Status = "canceled";
        job.Error = "已取消";
        job.UpdatedAt = DateTimeOffset.Now;
        store.SaveJob(job);
        WriteLog(id, "任务已取消。");
    }

    void CommitFailed(JobRecord job, string id, string message)
    {
        job.Status = "failed";
        job.Error = message;
        job.UpdatedAt = DateTimeOffset.Now;
        store.SaveJob(job);
        WriteLog(id, "失败：" + message);
    }

    void WriteLog(string id, string line)
    {
        try { log.Write(id, line); }
        catch (Exception) { }
    }
}

public sealed record ClearJobsResult(int Removed, int LogFailures);
