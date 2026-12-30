using System.Diagnostics;
using System.ComponentModel;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SupCraft.Server;

public sealed class MuxRunner
{
    const int MaxCaptureChars = 16 * 1024 * 1024;
    const int MaxLineChars = 64 * 1024;
    const int MaxDiagnosticChars = 4000;
    const int MaxFilenameBytes = 255;
    static readonly Regex ProgressPattern = new(@"Progress:\s*(\d+)%", RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    readonly AppPaths paths;
    readonly WorkspaceService workspace;

    public MuxRunner(AppPaths paths, WorkspaceService workspace)
    {
        this.paths = paths;
        this.workspace = workspace;
    }

    public async Task<IReadOnlyList<string>> RunAsync(JobRecord job, Action<string> log, Action<int> progress, CancellationToken cancellationToken)
    {
        await workspace.RevalidateAsync(job, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(job.SubtitlePath))
            throw new ApiException("subtitle_required", "封装任务缺少字幕文件。", "subtitlePath");
        var language = MuxLanguages.Resolve(job.MuxLanguage);
        bool overwrite = job.OverwriteOriginal;
        string overwriteDirectory = "";
        if (overwrite)
        {
            overwriteDirectory = Path.GetDirectoryName(Path.GetFullPath(job.SourcePath))
                ?? throw new ApiException("source_invalid", "源视频所在目录无效：" + job.SourcePath, "sourcePath");
            MuxSourceSnapshot.RequireUnchanged(job, job.SourcePath);
        }
        string tool = ResolveTool();
        object progressGate = new();
        int lastProgress = 0;
        void Report(int value)
        {
            int next = Math.Clamp(value, 0, 100);
            lock (progressGate)
            {
                if (next <= lastProgress) return;
                lastProgress = next;
                try { progress(next); }
                catch (Exception) { }
            }
        }
        void SafeLog(string line)
        {
            try { log(line ?? ""); }
            catch (Exception) { }
        }
        Report(5);
        OutputPublisher.JobTempDirectory? temp = null;
        try
        {
            temp = OutputPublisher.CreateTemp(overwrite ? overwriteDirectory : job.OutputDirectory);
            string workDirectory = temp.Path;
            var videoInfo = await IdentifyAsync(tool, job.SourcePath, workDirectory, "视频", SafeLog, overwrite, cancellationToken);
            var videoTracks = ValidateVideoTracks(videoInfo, job.SourcePath);
            cancellationToken.ThrowIfCancellationRequested();
            Report(12);
            var subtitleInfo = await IdentifyAsync(tool, job.SubtitlePath, workDirectory, "字幕", SafeLog, overwrite, cancellationToken);
            var subtitleTrack = ValidateSubtitleTrack(subtitleInfo, job.SubtitlePath);
            cancellationToken.ThrowIfCancellationRequested();
            Report(18);

            string tempOutput = Path.Combine(workDirectory, "mux-output.mkv");
            string sid = subtitleTrack.Id.ToString(CultureInfo.InvariantCulture);
            var args = new List<string> { "--ui-language", "en_US", "-o", tempOutput };
            foreach (var track in videoTracks.Where(track => IsSubtitle(track.Type)))
            {
                args.Add("--default-track-flag");
                args.Add(track.Id.ToString(CultureInfo.InvariantCulture) + ":no");
            }
            args.Add(job.SourcePath);
            args.Add("--language");
            args.Add(sid + ":" + language.Code);
            args.Add("--track-name");
            args.Add(sid + ":" + language.TrackName);
            args.Add("--default-track-flag");
            args.Add(sid + ":yes");
            args.Add("--forced-display-flag");
            args.Add(sid + ":no");
            args.Add(job.SubtitlePath);

            var warningLines = new List<string>();
            object warningGate = new();
            void OnLine(string line)
            {
                string text = line.Trim();
                if (text.Length == 0) return;
                var match = ProgressPattern.Match(text);
                if (match.Success && int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int percent))
                {
                    Report(18 + Math.Clamp(percent, 0, 100) * 72 / 100);
                    return;
                }
                text = LimitLine(text, MaxDiagnosticChars);
                lock (warningGate)
                {
                    if (warningLines.Count < 200) warningLines.Add(text);
                }
                SafeLog("mkvmerge：" + text);
            }

            var muxResult = await RunProcessAsync(tool, args, workDirectory, OnLine, OnLine, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (muxResult.ExitCode is not (0 or 1))
                throw new ApiException("mux_failed", $"mkvmerge 封装失败（退出码 {muxResult.ExitCode}）：{Summarize(muxResult.StandardError, muxResult.StandardOutput, warningLines)}");
            if (muxResult.ExitCode == 1)
            {
                SafeLog("mkvmerge 封装完成但有警告（退出码 1）。");
                if (muxResult.StandardError.Trim().Length > 0) SafeLog("警告：" + LimitLine(Collapse(muxResult.StandardError), MaxDiagnosticChars));
                lock (warningGate)
                {
                    foreach (string line in warningLines.TakeLast(20)) SafeLog("警告：" + line);
                }
                if (overwrite)
                {
                    string detail = Summarize(muxResult.StandardError, muxResult.StandardOutput, warningLines);
                    throw new ApiException("mux_validate_failed", $"无法安全覆盖原文件：mkvmerge 封装存在警告（退出码 1：{detail}），已拒绝替换。请改为另存输出并检查日志。");
                }
            }
            Report(92);
            var resultInfo = await IdentifyAsync(tool, tempOutput, workDirectory, "封装结果", SafeLog, overwrite, cancellationToken);
            ValidateResultTracks(videoTracks, resultInfo, language.Code, language.TrackName);
            if (overwrite) ValidateOverwriteResult(videoTracks, videoInfo, resultInfo, tempOutput);
            cancellationToken.ThrowIfCancellationRequested();
            Report(96);
            await workspace.RevalidateAsync(job, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (overwrite)
            {
                MuxSourceSnapshot.RequireUnchanged(job, job.SourcePath);
                string replaced = MuxAtomicReplace.Replace(tempOutput, job.SourcePath, overwriteDirectory, job, cancellationToken);
                Report(99);
                return [replaced];
            }
            string muxDirectory = await workspace.EnsureMuxOutputDirectoryAsync(job.OutputDirectory, cancellationToken);
            string published = Publish(tempOutput, muxDirectory, job.SourcePath, cancellationToken);
            Report(99);
            return [published];
        }
        finally
        {
            temp?.Delete(SafeLog);
        }
    }

    string ResolveTool()
    {
        string? custom = paths.IsDevelopment ? Environment.GetEnvironmentVariable("SUPCRAFT_MKVMERGE") : null;
        string tool = !string.IsNullOrWhiteSpace(custom)
            ? Path.GetFullPath(custom.Trim())
            : Path.Combine(paths.AppDirectory, "tools", "mux.sh");
        if (!File.Exists(tool)) throw new ApiException("mux_tool_missing", "封装组件未安装：" + tool);
        return tool;
    }

    async Task<MuxIdentify> IdentifyAsync(string tool, string path, string workDirectory, string label, Action<string> log, bool rejectWarnings, CancellationToken cancellationToken)
    {
        var args = new List<string> { "--ui-language", "en_US", "-J", path };
        var warnings = new List<string>();
        object warningGate = new();
        void OnError(string line)
        {
            string text = line.Trim();
            if (text.Length == 0) return;
            text = LimitLine(text, MaxDiagnosticChars);
            lock (warningGate)
            {
                if (warnings.Count < 200) warnings.Add(text);
            }
            log("mkvmerge：" + text);
        }
        var result = await RunProcessAsync(tool, args, workDirectory, null, OnError, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (result.ExitCode is not (0 or 1))
            throw new ApiException("mux_identify_failed", $"mkvmerge 无法识别{label}（退出码 {result.ExitCode}）：{Summarize(result.StandardError, result.StandardOutput, warnings)}");
        if (result.ExitCode == 1)
        {
            log($"mkvmerge 识别{label}有警告（退出码 1）。");
            lock (warningGate)
            {
                foreach (string line in warnings.TakeLast(20)) log("警告：" + line);
            }
        }
        MuxIdentify info;
        try
        {
            using var document = JsonDocument.Parse(result.StandardOutput);
            info = ParseIdentify(document.RootElement);
        }
        catch (JsonException)
        {
            throw new ApiException("mux_identify_failed", $"mkvmerge 识别{label}输出无效：" + path);
        }
        if (rejectWarnings)
        {
            var issues = new List<string>();
            if (result.ExitCode == 1) issues.Add("退出码 1");
            if (info.Warnings.Count > 0) issues.Add("warnings：" + string.Join(" | ", info.Warnings));
            if (info.Errors.Count > 0) issues.Add("errors：" + string.Join(" | ", info.Errors));
            if (issues.Count > 0)
            {
                string detail = LimitLine(Collapse(string.Join("；", issues)), MaxDiagnosticChars);
                log($"mkvmerge 识别{label}存在警告或错误：{detail}");
                throw new ApiException("mux_validate_failed", $"无法安全覆盖原文件：mkvmerge 识别{label}存在警告或错误（{detail}），已拒绝替换。请改为另存输出并检查日志。");
            }
        }
        return info;
    }

    static MuxIdentify ParseIdentify(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("tracks", out var tracksElement)
            || tracksElement.ValueKind != JsonValueKind.Array)
            throw new ApiException("mux_identify_failed", "mkvmerge 识别输出缺少轨道信息。");

        bool recognized = true;
        bool supported = true;
        string? containerType = null;
        if (root.TryGetProperty("container", out var container) && container.ValueKind == JsonValueKind.Object)
        {
            if (container.TryGetProperty("recognized", out var recognizedValue) && recognizedValue.ValueKind == JsonValueKind.False) recognized = false;
            if (container.TryGetProperty("supported", out var supportedValue) && supportedValue.ValueKind == JsonValueKind.False) supported = false;
            containerType = ReadString(container, "type");
        }

        var tracks = new List<MuxTrack>();
        int index = 0;
        foreach (var item in tracksElement.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) throw new ApiException("mux_identify_failed", "mkvmerge 识别输出格式无效。");
            int id = index;
            if (item.TryGetProperty("id", out var idValue))
            {
                if (idValue.ValueKind != JsonValueKind.Number || !idValue.TryGetInt32(out id))
                    throw new ApiException("mux_identify_failed", "mkvmerge 识别输出格式无效。");
            }
            string type = ReadString(item, "type") ?? "";
            string codec = ReadString(item, "codec") ?? "";
            string? language = null;
            string? trackName = null;
            bool? defaultTrack = null;
            bool? forcedTrack = null;
            if (item.TryGetProperty("properties", out var properties) && properties.ValueKind == JsonValueKind.Object)
            {
                string? languageIetf = ReadString(properties, "language_ietf");
                language = !string.IsNullOrWhiteSpace(languageIetf) ? languageIetf : ReadString(properties, "language");
                trackName = ReadString(properties, "track_name");
                defaultTrack = ReadBool(properties, "default_track");
                forcedTrack = ReadBool(properties, "forced_track");
            }
            tracks.Add(new MuxTrack(id, type, codec, language, trackName, defaultTrack, forcedTrack));
            index++;
        }
        var warnings = new List<string>();
        ReadJsonMessages(root, "warnings", warnings);
        var errors = new List<string>();
        ReadJsonMessages(root, "errors", errors);
        int attachmentCount = ReadAttachmentCount(root);
        long chapterEntryCount = ReadChapterEntryCount(root);
        return new MuxIdentify(tracks, recognized, supported, containerType, attachmentCount, chapterEntryCount, warnings, errors);
    }

    static void ReadJsonMessages(JsonElement root, string propertyName, List<string> messages)
    {
        if (!root.TryGetProperty(propertyName, out var value) || value.ValueKind == JsonValueKind.Null) return;
        if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in value.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Null) continue;
                messages.Add(item.ValueKind == JsonValueKind.String ? (item.GetString() ?? "") : item.GetRawText());
            }
            return;
        }
        if (value.ValueKind == JsonValueKind.String)
        {
            string text = value.GetString() ?? "";
            if (text.Length > 0) messages.Add(text);
            return;
        }
        messages.Add(value.GetRawText());
    }

    static int ReadAttachmentCount(JsonElement root)
    {
        if (!root.TryGetProperty("attachments", out var value) || value.ValueKind != JsonValueKind.Array) return 0;
        return value.GetArrayLength();
    }

    static long ReadChapterEntryCount(JsonElement root)
    {
        if (!root.TryGetProperty("chapters", out var value) || value.ValueKind == JsonValueKind.Null) return 0;
        if (value.ValueKind == JsonValueKind.Number)
            return value.TryGetInt64(out long count) ? count : 0;
        if (value.ValueKind == JsonValueKind.Array)
        {
            long total = 0;
            foreach (var item in value.EnumerateArray()) total += ReadChapterNumEntries(item);
            return total;
        }
        if (value.ValueKind == JsonValueKind.Object) return ReadChapterNumEntries(value);
        return 0;
    }

    static long ReadChapterNumEntries(JsonElement chapter)
    {
        if (chapter.ValueKind != JsonValueKind.Object) return 0;
        if (!chapter.TryGetProperty("num_entries", out var entries) || entries.ValueKind != JsonValueKind.Number) return 0;
        return entries.TryGetInt64(out long count) ? count : 0;
    }

    static string? ReadString(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null) return null;
        if (value.ValueKind != JsonValueKind.String) throw new ApiException("mux_identify_failed", "mkvmerge 识别输出格式无效。");
        return value.GetString();
    }

    static bool? ReadBool(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null) return null;
        if (value.ValueKind == JsonValueKind.True) return true;
        if (value.ValueKind == JsonValueKind.False) return false;
        throw new ApiException("mux_identify_failed", "mkvmerge 识别输出格式无效。");
    }

    static IReadOnlyList<MuxTrack> ValidateVideoTracks(MuxIdentify info, string path)
    {
        if (!info.Recognized || !info.Supported)
            throw new ApiException("mux_media_invalid", "不是有效的 MKV 视频：" + path);
        if (!string.IsNullOrEmpty(info.ContainerType) && !info.ContainerType.Contains("matroska", StringComparison.OrdinalIgnoreCase))
            throw new ApiException("mux_media_invalid", "不是有效的 MKV 视频：" + path);
        if (info.Tracks.Count == 0 || !info.Tracks.Any(track => track.Type.Equals("video", StringComparison.OrdinalIgnoreCase)))
            throw new ApiException("mux_media_invalid", "MKV 视频不含视频轨：" + path);
        return info.Tracks;
    }

    static MuxTrack ValidateSubtitleTrack(MuxIdentify info, string path)
    {
        if (!info.Recognized || !info.Supported || info.Tracks.Count != 1)
            throw new ApiException("subtitle_invalid", "SUP 字幕必须是单轨 PGS：" + path);
        MuxTrack track = info.Tracks[0];
        if (!IsSubtitle(track.Type) || !track.Codec.Contains("PGS", StringComparison.OrdinalIgnoreCase))
            throw new ApiException("subtitle_invalid", "SUP 字幕必须是单轨 PGS：" + path);
        return track;
    }

    static void ValidateResultTracks(IReadOnlyList<MuxTrack> originals, MuxIdentify result, string expectedLanguage, string expectedTrackName)
    {
        if (!result.Recognized || !result.Supported || result.Tracks.Count != originals.Count + 1)
            throw new ApiException("mux_validate_failed", "封装结果的新增轨道数量不正确。");
        for (int i = 0; i < originals.Count; i++)
        {
            if (IsSubtitle(originals[i].Type) && result.Tracks[i].DefaultTrack == true)
                throw new ApiException("mux_validate_failed", "原有字幕轨道未关闭默认标志。");
        }
        MuxTrack added = result.Tracks[originals.Count];
        if (!IsSubtitle(added.Type) || !added.Codec.Contains("PGS", StringComparison.OrdinalIgnoreCase))
            throw new ApiException("mux_validate_failed", "封装结果缺少新增的 PGS 字幕轨。");
        if (!string.Equals(added.Language, expectedLanguage, StringComparison.OrdinalIgnoreCase))
            throw new ApiException("mux_validate_failed", $"新增字幕轨语言不是 {expectedLanguage}。");
        if (!string.Equals(added.TrackName, expectedTrackName, StringComparison.Ordinal))
            throw new ApiException("mux_validate_failed", $"新增字幕轨名称不是{expectedTrackName}。");
        if (added.DefaultTrack != true)
            throw new ApiException("mux_validate_failed", "新增字幕轨未设为默认。");
        if (added.ForcedTrack == true)
            throw new ApiException("mux_validate_failed", "新增字幕轨不能设为强制。");
    }

    static void ValidateOverwriteResult(IReadOnlyList<MuxTrack> originals, MuxIdentify originalInfo, MuxIdentify result, string tempOutput)
    {
        for (int i = 0; i < originals.Count; i++)
        {
            MuxTrack expected = originals[i];
            MuxTrack actual = result.Tracks[i];
            if (!string.Equals(expected.Type, actual.Type, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(expected.Codec, actual.Codec, StringComparison.OrdinalIgnoreCase))
                throw new ApiException("mux_validate_failed", "无法安全覆盖原文件：封装结果改变了原有轨道类型或编码，已拒绝替换。请改为另存输出并检查日志。");
        }
        if (originalInfo.AttachmentCount != result.AttachmentCount)
            throw new ApiException("mux_validate_failed", $"无法安全覆盖原文件：封装结果附件数量不一致（原 {originalInfo.AttachmentCount}，新 {result.AttachmentCount}），已拒绝替换。请改为另存输出并检查日志。");
        if (originalInfo.ChapterEntryCount != result.ChapterEntryCount)
            throw new ApiException("mux_validate_failed", $"无法安全覆盖原文件：封装结果章节条目总数不一致（原 {originalInfo.ChapterEntryCount}，新 {result.ChapterEntryCount}），已拒绝替换。请改为另存输出并检查日志。");
        if (!File.Exists(tempOutput) || OutputPublisher.IsSymbolicLink(tempOutput))
            throw new ApiException("mux_validate_failed", "无法安全覆盖原文件：封装输出文件缺失，已拒绝替换。请改为另存输出并检查日志。");
        if (new FileInfo(tempOutput).Length <= 0)
            throw new ApiException("mux_validate_failed", "无法安全覆盖原文件：封装输出文件为空，已拒绝替换。请改为另存输出并检查日志。");
    }

    static bool IsSubtitle(string type) => type.StartsWith("subtitle", StringComparison.OrdinalIgnoreCase);

    static string Publish(string tempOutput, string muxDirectory, string sourceVideoPath, CancellationToken cancellationToken)
    {
        if (!File.Exists(tempOutput) || OutputPublisher.IsSymbolicLink(tempOutput)) throw new ApiException("mux_failed", "未生成封装输出文件。");
        if (OutputPublisher.IsSymbolicLink(muxDirectory) || !Directory.Exists(muxDirectory))
            throw new ApiException("output_invalid", "“已封装”子目录位置无效或为符号链接：" + muxDirectory);
        string stem = Path.GetFileNameWithoutExtension(sourceVideoPath);
        if (string.IsNullOrWhiteSpace(stem)) stem = "output";
        for (int suffix = 0; suffix < 10000; suffix++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string tag = suffix == 0 ? "" : " (" + suffix.ToString(CultureInfo.InvariantCulture) + ")";
            int stemBudget = MaxFilenameBytes - Encoding.UTF8.GetByteCount(tag) - Encoding.UTF8.GetByteCount(".mkv");
            string name = TruncateUtf8(stem, stemBudget) + tag + ".mkv";
            string destination = Path.Combine(muxDirectory, name);
            if (PathExists(destination)) continue;
            try
            {
                File.Move(tempOutput, destination, overwrite: false);
                return destination;
            }
            catch (IOException ex)
            {
                if (PathExists(destination) && suffix < 9999) continue;
                throw new ApiException("mux_failed", "无法发布封装输出：" + ex.Message);
            }
            catch (UnauthorizedAccessException)
            {
                throw new ApiException("output_not_writable", "无法写入封装输出目录：" + muxDirectory);
            }
        }
        throw new ApiException("mux_failed", "无法生成不重名的封装输出文件。");
    }

    static bool PathExists(string path) => File.Exists(path) || Directory.Exists(path) || OutputPublisher.IsSymbolicLink(path);

    static string TruncateUtf8(string value, int maxBytes)
    {
        if (maxBytes <= 0) return "";
        if (Encoding.UTF8.GetByteCount(value) <= maxBytes) return value;
        var builder = new StringBuilder();
        int used = 0;
        foreach (var rune in value.EnumerateRunes())
        {
            if (used + rune.Utf8SequenceLength > maxBytes) break;
            builder.Append(rune.ToString());
            used += rune.Utf8SequenceLength;
        }
        return builder.ToString();
    }

    async Task<ProcessResult> RunProcessAsync(string tool, IReadOnlyList<string> args, string workingDirectory, Action<string>? onOutputLine, Action<string>? onErrorLine, CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = tool,
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (string arg in args) startInfo.ArgumentList.Add(arg);
        ConfigureEnvironment(startInfo);

        using var process = new Process { StartInfo = startInfo };
        bool started;
        try { started = process.Start(); }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException or PlatformNotSupportedException)
        {
            throw new ApiException("mux_failed", "无法启动 mkvmerge 工具：" + ex.Message);
        }
        if (!started) throw new ApiException("mux_failed", "无法启动 mkvmerge 工具。");
        try { process.StandardInput.Close(); }
        catch (Exception) { }

        var stdout = new StringBuilder();
        var stderr = new StringBuilder();
        Task outputTask = PumpAsync(process.StandardOutput, stdout, onOutputLine);
        Task errorTask = PumpAsync(process.StandardError, stderr, onErrorLine);
        try
        {
            await process.WaitForExitAsync(cancellationToken);
            await Task.WhenAll(outputTask, errorTask);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            KillProcessTree(process);
            try { await process.WaitForExitAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5)); }
            catch (Exception) { }
            try { await Task.WhenAll(outputTask, errorTask).WaitAsync(TimeSpan.FromSeconds(5)); }
            catch (Exception) { }
            throw;
        }
        finally
        {
            if (!process.HasExited) KillProcessTree(process);
        }
        return new ProcessResult(process.ExitCode, stdout.ToString(), stderr.ToString());
    }

    static async Task PumpAsync(StreamReader reader, StringBuilder buffer, Action<string>? onLine)
    {
        var chunk = new char[2048];
        var line = new StringBuilder();
        bool truncated = false;
        void Flush()
        {
            if (line.Length == 0 && !truncated) return;
            string text = line.ToString();
            if (truncated) text += "…";
            line.Clear();
            truncated = false;
            if (buffer.Length < MaxCaptureChars)
            {
                int remaining = MaxCaptureChars - buffer.Length;
                int newlineLength = Environment.NewLine.Length;
                if (text.Length + newlineLength <= remaining)
                {
                    buffer.AppendLine(text);
                }
                else
                {
                    int take = Math.Min(text.Length, remaining);
                    if (take > 0) buffer.Append(text, 0, take);
                }
            }
            if (onLine == null) return;
            try { onLine(text); }
            catch (Exception) { }
        }
        while (true)
        {
            int read;
            try { read = await reader.ReadAsync(chunk.AsMemory(), CancellationToken.None); }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException) { break; }
            if (read <= 0) break;
            for (int i = 0; i < read; i++)
            {
                char character = chunk[i];
                if (character == '\r' || character == '\n')
                {
                    Flush();
                    continue;
                }
                if (line.Length < MaxLineChars) line.Append(character);
                else truncated = true;
            }
        }
        Flush();
    }

    static void ConfigureEnvironment(ProcessStartInfo startInfo)
    {
        string? pathValue = Environment.GetEnvironmentVariable("PATH");
        startInfo.Environment.Clear();
        startInfo.Environment["PATH"] = string.IsNullOrWhiteSpace(pathValue) ? "/usr/local/bin:/usr/bin:/bin" : pathValue;
        foreach (string key in new[] { "HOME", "TMPDIR", "TEMP", "TMP", "LANG", "LC_ALL", "LC_CTYPE", "TZ" })
        {
            string? value = Environment.GetEnvironmentVariable(key);
            if (!string.IsNullOrEmpty(value)) startInfo.Environment[key] = value;
        }
    }

    static void KillProcessTree(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch (Exception)
        {
            try
            {
                if (!process.HasExited) process.Kill();
            }
            catch (Exception) { }
        }
    }

    static string LimitLine(string value, int maxChars)
        => value.Length <= maxChars ? value : value[..maxChars] + "…";

    static string Collapse(string value) => value.Replace('\r', ' ').Replace('\n', ' ').Trim();

    static string Summarize(string standardError, string standardOutput, IEnumerable<string>? lines = null)
    {
        string text = !string.IsNullOrWhiteSpace(standardError) ? standardError : standardOutput;
        if (string.IsNullOrWhiteSpace(text) && lines != null) text = string.Join(" | ", lines);
        text = Collapse(text);
        if (text.Length > 800) text = text[^800..];
        return text.Length == 0 ? "无详细信息" : text;
    }

    sealed record MuxTrack(int Id, string Type, string Codec, string? Language, string? TrackName, bool? DefaultTrack, bool? ForcedTrack);
    sealed record MuxIdentify(
        IReadOnlyList<MuxTrack> Tracks,
        bool Recognized,
        bool Supported,
        string? ContainerType,
        int AttachmentCount,
        long ChapterEntryCount,
        IReadOnlyList<string> Warnings,
        IReadOnlyList<string> Errors);
    sealed record ProcessResult(int ExitCode, string StandardOutput, string StandardError);
}
