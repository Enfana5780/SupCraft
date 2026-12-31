using System.Text.Json;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using SupCraft.Server;

if (args is [SupCraft.Core.FramePgs.Command, ..])
{
    Environment.ExitCode = SupCraft.Core.FramePgs.RunWorker(args);
    return;
}

var builder = WebApplication.CreateBuilder(args);
var paths = new AppPaths();
bool useSocket = Environment.GetEnvironmentVariable("TRIM_APPDEST") is not null
    || args.Contains("--socket")
    || (!paths.IsDevelopment && OperatingSystem.IsLinux());
string socketPath = paths.SocketPath;
int socketIndex = Array.IndexOf(args, "--socket");
if (socketIndex >= 0 && socketIndex + 1 < args.Length) socketPath = Path.GetFullPath(args[socketIndex + 1]);

builder.WebHost.ConfigureKestrel(options =>
{
    options.AddServerHeader = false;
    if (useSocket)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(socketPath)!);
        if (File.Exists(socketPath)) File.Delete(socketPath);
        options.ListenUnixSocket(socketPath);
    }
    else
    {
        options.ListenLocalhost(int.TryParse(Environment.GetEnvironmentVariable("SUPCRAFT_PORT"), out int port) ? port : 5080);
    }
});

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    options.SerializerOptions.WriteIndented = false;
});
builder.Services.AddSingleton(paths);
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<StateStore>();
builder.Services.AddSingleton<AuthService>();
builder.Services.AddSingleton<WorkspaceService>();
builder.Services.AddSingleton<FileService>();
builder.Services.AddSingleton<FontService>();
builder.Services.AddSingleton<ConversionRunner>();
builder.Services.AddSingleton<MuxRunner>();
builder.Services.AddSingleton<MuxMediaService>();
builder.Services.AddSingleton<JobLog>();
builder.Services.AddSingleton<JobQueue>();
builder.Services.AddHostedService(provider => provider.GetRequiredService<JobQueue>());

var app = builder.Build();
var auth = app.Services.GetRequiredService<AuthService>();
var workspace = app.Services.GetRequiredService<WorkspaceService>();
var files = app.Services.GetRequiredService<FileService>();
var fonts = app.Services.GetRequiredService<FontService>();
var media = app.Services.GetRequiredService<MuxMediaService>();
var store = app.Services.GetRequiredService<StateStore>();
var queue = app.Services.GetRequiredService<JobQueue>();
var logs = app.Services.GetRequiredService<JobLog>();
var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("SupCraft");

app.Use(async (context, next) =>
{
    if (context.Request.Path.Equals("/app/supcraft", StringComparison.Ordinal))
    {
        context.Response.Redirect("/app/supcraft/");
        return;
    }
    await next();
});
app.UsePathBase("/app/supcraft");
app.UseRouting();

app.Use(async (context, next) =>
{
    try
    {
        await next();
    }
    catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
    {
        if (!context.Response.HasStarted) context.Response.StatusCode = 499;
    }
    catch (ApiException ex)
    {
        if (context.Response.HasStarted) throw;
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await context.Response.WriteAsJsonAsync(new ApiError(ex.Code, ex.Message, ex.Field));
    }
    catch (BadHttpRequestException)
    {
        if (context.Response.HasStarted) throw;
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await context.Response.WriteAsJsonAsync(new ApiError("request_invalid", "请求参数或请求体无效。"));
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Unhandled request failure");
        if (context.Response.HasStarted) throw;
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        await context.Response.WriteAsJsonAsync(new ApiError("internal_error", "服务器内部错误。"));
    }
});

app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api")
        && !context.Request.Path.StartsWithSegments("/api/health"))
    {
        if (!auth.IsAdmin(context))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new ApiError("admin_required", "仅管理员可访问：需要有效的管理员身份和用户标识。"));
            return;
        }
        if (!auth.TryGetGatewayConfiguration(out string gatewayError))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new ApiError("auth_unavailable", gatewayError));
            return;
        }
    }
    await next();
});

var contentTypeProvider = new FileExtensionContentTypeProvider();
contentTypeProvider.Mappings[".webmanifest"] = "application/manifest+json";
if (Directory.Exists(paths.WebRoot))
{
    var fileProvider = new PhysicalFileProvider(paths.WebRoot);
    app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = fileProvider });
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = fileProvider,
        ContentTypeProvider = contentTypeProvider,
        OnPrepareResponse = context =>
        {
            var headers = context.Context.Response.Headers;
            if (context.File.Name.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
                headers.CacheControl = "no-store";
            else
                headers.CacheControl = "no-cache, must-revalidate";
        }
    });
}

app.MapGet("/api/health", () => Results.Json(new
{
    status = "ok",
    version = typeof(Program).Assembly.GetName().Version?.ToString(3),
    development = paths.IsDevelopment
}));

app.MapGet("/api/settings", async (CancellationToken cancellationToken) =>
    Results.Json(await workspace.GetSettingsAsync(cancellationToken)));

app.MapPut("/api/settings", async (HttpRequest request, CancellationToken cancellationToken) =>
    Results.Json(await workspace.SaveSettingsAsync(await ReadBodyAsync<AppSettings>(request, cancellationToken), cancellationToken)));

app.MapPost("/api/settings", async (HttpRequest request, CancellationToken cancellationToken) =>
    Results.Json(await workspace.SaveSettingsAsync(await ReadBodyAsync<AppSettings>(request, cancellationToken), cancellationToken)));

app.MapGet("/api/auth/paths", async (CancellationToken cancellationToken) =>
{
    var roots = await auth.GetAuthorizedRootsAsync(false, cancellationToken);
    return Results.Json(new { roots, development = auth.IsDevelopment });
});

app.MapPost("/api/auth/refresh", async (CancellationToken cancellationToken) =>
{
    var roots = await auth.GetAuthorizedRootsAsync(true, cancellationToken);
    return Results.Json(new { roots, development = auth.IsDevelopment });
});

app.MapGet("/api/folders", async (string? path, CancellationToken cancellationToken) =>
    Results.Json(await files.ListFoldersAsync(path, cancellationToken)));

app.MapGet("/api/files", async (string? path, CancellationToken cancellationToken) =>
    Results.Json(await files.ListAsync(path, cancellationToken)));

app.MapPost("/api/fonts/analyze", async (HttpRequest httpRequest, CancellationToken cancellationToken) =>
{
    var request = await ReadBodyAsync<FontAnalyzeRequest>(httpRequest, cancellationToken);
    bool useBuiltin = request.UseBuiltinFallback ?? store.LoadSettings().UseBuiltinFallback;
    return Results.Json(await fonts.AnalyzeAsync(request.SourcePaths, request.FontDirectory, useBuiltin, cancellationToken));
});

app.MapGet("/api/jobs", () => Results.Json(store.LoadJobs()));

app.MapPost("/api/jobs/clear", async (HttpRequest request, CancellationToken cancellationToken) =>
{
    var body = await ReadBodyAsync<ClearJobsRequest>(request, cancellationToken);
    if (body.Confirm != true) throw new ApiException("confirm_required", "需要确认清空已结束任务。", "confirm");
    return Results.Json(queue.ClearFinished());
});

app.MapGet("/api/jobs/{id}", (string id) =>
{
    var job = store.LoadJob(id);
    return job == null ? Results.NotFound(new ApiError("job_not_found", "任务不存在。")) : Results.Json(job);
});

app.MapGet("/api/jobs/{id}/log", (string id, int? tail) =>
{
    if (store.LoadJob(id) == null) return Results.NotFound(new ApiError("job_not_found", "任务不存在。"));
    return Results.Text(logs.ReadTail(id, Math.Clamp(tail ?? 300, 20, 2000)), "text/plain; charset=utf-8");
});

app.MapPost("/api/jobs/{id}/cancel", (string id) =>
{
    if (!queue.Cancel(id)) return Results.BadRequest(new ApiError("job_not_cancelable", "任务不存在或已结束。"));
    return Results.Json(new { ok = true });
});

app.MapPost("/api/jobs/{id}/retry", async (string id, CancellationToken cancellationToken) =>
{
    var job = store.LoadJob(id);
    if (job == null) return Results.NotFound(new ApiError("job_not_found", "任务不存在。"));
    if (job.Status is "running") throw new ApiException("job_running", "任务运行中，不能重试。");
    if (JobKinds.IsMux(job) && job.OverwriteOriginal && job.Status == "completed")
        throw new ApiException("overwrite_retry_forbidden", "已完成的覆盖原文件任务不能重试。");
    if (!JobKinds.IsMux(job))
    {
        var options = job.Options ?? new JobOptions();
        ConversionRunner.ValidateOptions(options);
        RequestValidation.ValidateFontReplacements(job.FontReplacements);
    }
    int? currentUid = auth.GetCurrentUserId();
    if (!auth.IsDevelopment && currentUid is null)
        throw new ApiException("auth_unavailable", "缺少管理员用户标识，无法重试任务。");
    var candidate = job with { SubmitterUid = currentUid ?? job.SubmitterUid };
    await workspace.RevalidateAsync(candidate, cancellationToken);
    var retried = await queue.RetryAsync(id, currentUid);
    return retried == null ? Results.NotFound(new ApiError("job_not_found", "任务不存在。")) : Results.Json(retried);
});

app.MapPost("/api/jobs", async (HttpRequest httpRequest, CancellationToken cancellationToken) =>
{
    var request = await ReadBodyAsync<CreateJobsRequest>(httpRequest, cancellationToken);
    var rawSources = request.SourcePaths ?? new List<string>();
    if (rawSources.Count == 0) throw new ApiException("source_required", "请选择至少一个字幕文件。", "sourcePaths");
    var options = request.Options ?? new JobOptions();
    ConversionRunner.ValidateOptions(options);
    RequestValidation.ValidateFontReplacements(request.FontReplacements);
    int? uid = auth.GetCurrentUserId();
    if (!auth.IsDevelopment && uid is null)
        throw new ApiException("auth_unavailable", "缺少管理员用户标识，无法提交任务。");
    string output = request.OutputDirectory ?? "";
    string? font = string.IsNullOrWhiteSpace(request.FontDirectory) ? null : request.FontDirectory;
    var (roots, validatedOutput, validatedFont) = await workspace.ValidateJobAsync(output, font, cancellationToken);
    var sourcePaths = new List<string>();
    var seen = new HashSet<string>(AppPaths.PathComparer);
    foreach (string? raw in rawSources)
    {
        string source = await workspace.ValidateSourceFileAsync(raw ?? "", roots, uid, cancellationToken);
        if (seen.Add(source)) sourcePaths.Add(source);
    }
    var jobs = new List<JobRecord>();
    foreach (string source in sourcePaths)
    {
        var job = new JobRecord
        {
            Id = "job_" + Guid.NewGuid().ToString("N"),
            SourcePath = source,
            OutputDirectory = validatedOutput,
            FontDirectory = validatedFont,
            Options = options,
            FontReplacements = new Dictionary<string, string>(request.FontReplacements ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase),
            SubmitterUid = uid
        };
        jobs.Add(await queue.EnqueueAsync(job));
    }
    return Results.Json(jobs);
});

app.MapPost("/api/media/list", async (HttpRequest httpRequest, CancellationToken cancellationToken) =>
{
    var request = await ReadBodyAsync<MediaListRequest>(httpRequest, cancellationToken);
    return Results.Json(await media.ListAsync(request, cancellationToken));
});

app.MapPost("/api/media/sup", async (HttpContext context, HttpRequest httpRequest, CancellationToken cancellationToken) =>
{
    var request = await ReadBodyAsync<MediaSupRequest>(httpRequest, cancellationToken);
    string file = await media.ValidateSupAsync(request.Path, cancellationToken);
    FileStream stream;
    try
    {
        stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
        throw new ApiException("file_unreadable", "无法读取 SUP 文件：" + file, "path");
    }
    await using (stream)
    {
        if (stream.Length > MuxLimits.MaxSupBytes)
            throw new ApiException("file_too_large", "SUP 文件超过 512 MiB 限制。", "path");
        context.Response.StatusCode = StatusCodes.Status200OK;
        context.Response.ContentType = "application/octet-stream";
        context.Response.ContentLength = stream.Length;
        context.Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate, max-age=0";
        context.Response.Headers["Pragma"] = "no-cache";
        context.Response.Headers["Expires"] = "0";
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        await stream.CopyToAsync(context.Response.Body, cancellationToken);
    }
});

app.MapPost("/api/mux/match", async (HttpRequest httpRequest, CancellationToken cancellationToken) =>
{
    var request = await ReadBodyAsync<MuxMatchRequest>(httpRequest, cancellationToken);
    return Results.Json(await media.MatchAsync(request, cancellationToken));
});

app.MapPost("/api/mux/jobs", async (HttpRequest httpRequest, CancellationToken cancellationToken) =>
{
    var request = await ReadBodyAsync<MuxJobsRequest>(httpRequest, cancellationToken);
    var pairs = request.Pairs ?? [];
    if (pairs.Count == 0) throw new ApiException("pairs_required", "请选择至少一个封装任务。", "pairs");
    var language = MuxLanguages.Resolve(request.MuxLanguage);
    bool overwrite = request.OverwriteOriginal;
    int? uid = auth.GetCurrentUserId();
    if (!auth.IsDevelopment && uid is null)
        throw new ApiException("auth_unavailable", "缺少管理员用户标识，无法提交任务。");
    IReadOnlyList<string> roots;
    string validatedOutput = "";
    if (overwrite)
    {
        roots = await auth.GetAuthorizedRootsAsync(false, cancellationToken);
    }
    else
    {
        var outputValidation = await workspace.ValidateMuxOutputAsync(request.OutputDirectory, uid, cancellationToken);
        roots = outputValidation.Roots;
        validatedOutput = outputValidation.Output;
    }
    var validated = new List<(string Video, string Subtitle, string Directory, long Length, long ModifiedUtcTicks)>();
    var seenVideos = new HashSet<string>(AppPaths.PathComparer);
    foreach (var pair in pairs)
    {
        if (pair == null) throw new ApiException("pairs_invalid", "封装任务格式无效。", "pairs");
        string video;
        string subtitle;
        string directory;
        if (overwrite)
        {
            (video, directory) = await workspace.ValidateMuxOverwriteTargetAsync(pair.VideoPath, roots, uid, "pairs", cancellationToken);
            subtitle = await workspace.ValidateMuxSourceFileAsync(pair.SubtitlePath, ".sup", roots, uid, "pairs", cancellationToken);
            if (!seenVideos.Add(video))
                throw new ApiException("duplicate_video", "同一个视频不能重复提交：" + video, "pairs");
            queue.EnsureCanEnqueueOverwrite(video);
        }
        else
        {
            video = await workspace.ValidateMuxSourceFileAsync(pair.VideoPath, ".mkv", roots, uid, "pairs", cancellationToken);
            subtitle = await workspace.ValidateMuxSourceFileAsync(pair.SubtitlePath, ".sup", roots, uid, "pairs", cancellationToken);
            if (!seenVideos.Add(video))
                throw new ApiException("duplicate_video", "同一个视频不能重复提交：" + video, "pairs");
            directory = validatedOutput;
        }
        var snapshot = MuxSourceSnapshot.Capture(video);
        validated.Add((video, subtitle, directory, snapshot.Length, snapshot.ModifiedUtcTicks));
    }
    if (!overwrite)
        await workspace.EnsureMuxOutputDirectoryAsync(validatedOutput, cancellationToken);
    var jobs = new List<JobRecord>();
    foreach (var (video, subtitle, directory, length, modifiedTicks) in validated)
    {
        var job = new JobRecord
        {
            Id = "job_" + Guid.NewGuid().ToString("N"),
            Kind = JobKinds.Mux,
            SourcePath = video,
            SubtitlePath = subtitle,
            OutputDirectory = directory,
            MuxLanguage = language.Code,
            OverwriteOriginal = overwrite,
            SourceLength = length,
            SourceModifiedUtcTicks = modifiedTicks,
            FontDirectory = null,
            Options = new JobOptions(),
            FontReplacements = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
            SubmitterUid = uid
        };
        jobs.Add(await queue.EnqueueAsync(job));
    }
    return Results.Json(jobs);
});

app.MapFallback(async (HttpContext context) =>
{
    if (context.Request.Path.StartsWithSegments("/api"))
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        await context.Response.WriteAsJsonAsync(new ApiError("not_found", "接口不存在。"));
        return;
    }
    string index = Path.Combine(paths.WebRoot, "index.html");
    if (!File.Exists(index))
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        await context.Response.WriteAsync("SupCraft 前端资源未安装。");
        return;
    }
    context.Response.ContentType = "text/html; charset=utf-8";
    context.Response.Headers.CacheControl = "no-store";
    await context.Response.SendFileAsync(index);
});

logger.LogInformation("SupCraft server starting; socket={Socket}; web={Web}; data={Data}; dev={Dev}", useSocket ? socketPath : "http://127.0.0.1:5080", paths.WebRoot, paths.DataDirectory, paths.IsDevelopment);
app.Run();

static async Task<T> ReadBodyAsync<T>(HttpRequest request, CancellationToken cancellationToken)
{
    try
    {
        return await request.ReadFromJsonAsync<T>(cancellationToken)
            ?? throw new ApiException("body_required", "请求体不能为空。");
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
    catch (JsonException) { throw new ApiException("body_invalid", "请求体 JSON 无效。"); }
    catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or BadHttpRequestException)
    { throw new ApiException("body_invalid", "请求体格式无效。"); }
}

public sealed record FontAnalyzeRequest(List<string> SourcePaths, string? FontDirectory, bool? UseBuiltinFallback);

public sealed record ClearJobsRequest(bool? Confirm);
