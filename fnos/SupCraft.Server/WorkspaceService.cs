using SupCraft.Core;

namespace SupCraft.Server;

public sealed record SettingsView(
    AppSettings Settings,
    IReadOnlyList<string> AuthorizedRoots,
    IReadOnlyList<string> Issues,
    bool Development,
    string BuiltinFontDirectory,
    bool BuiltinFontAvailable);

public sealed class WorkspaceService
{
    readonly AppPaths paths;
    readonly StateStore store;
    readonly AuthService auth;
    readonly ILogger<WorkspaceService> logger;

    public WorkspaceService(AppPaths paths, StateStore store, AuthService auth, ILogger<WorkspaceService> logger)
    {
        this.paths = paths;
        this.store = store;
        this.auth = auth;
        this.logger = logger;
    }

    public async Task<SettingsView> GetSettingsAsync(CancellationToken cancellationToken)
    {
        AppSettings settings = store.LoadSettings();
        var roots = await auth.GetAuthorizedRootsAsync(false, cancellationToken);
        var issues = await ValidateAsync(settings, roots, cancellationToken, probeWrites: false);
        return new SettingsView(settings, roots, issues, auth.IsDevelopment, paths.BuiltinFontDirectory, HasBuiltinFonts());
    }

    public async Task<SettingsView> SaveSettingsAsync(AppSettings settings, CancellationToken cancellationToken)
    {
        if (settings == null) throw new ApiException("body_required", "请求体不能为空。");
        var roots = await auth.GetAuthorizedRootsAsync(true, cancellationToken);
        var issues = await ValidateAsync(settings, roots, cancellationToken, probeWrites: true);
        if (issues.Count > 0) throw new ApiException("settings_invalid", string.Join("；", issues));
        store.SaveSettings(settings);
        return new SettingsView(settings, roots, [], auth.IsDevelopment, paths.BuiltinFontDirectory, HasBuiltinFonts());
    }

    public async Task<(IReadOnlyList<string> Roots, string Output, string? Font)> ValidateJobAsync(string outputDirectory, string? fontDirectory, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(outputDirectory)) throw new ApiException("output_required", "请选择输出目录。", "outputDirectory");
        var roots = await auth.GetAuthorizedRootsAsync(false, cancellationToken);
        string output = auth.RequireExistingDirectory(outputDirectory, roots);
        if (!await auth.CheckUserAclAsync(output, true, cancellationToken))
            throw new ApiException("output_not_writable", "当前管理员对输出目录没有写权限。", "outputDirectory");
        await auth.ProbeWriteAsync(output, cancellationToken);
        string? font = null;
        if (!string.IsNullOrWhiteSpace(fontDirectory))
            font = await ValidateFontDirectoryAsync(fontDirectory, roots, auth.GetCurrentUserId(), true, false, cancellationToken);
        return (roots, output, font);
    }

    public async Task<string> ValidateFontDirectoryAsync(string directory, IReadOnlyList<string> roots, int? userId, bool requireFonts, bool submitter, CancellationToken cancellationToken)
    {
        string font = auth.RequireExistingDirectory(directory, roots);
        string actor = submitter ? "提交者当前" : "当前管理员";
        if (!await auth.CheckUserAclAsync(font, false, userId, cancellationToken))
            throw new ApiException("font_invalid", actor + "对字体目录没有读权限。", "fontDirectory");
        string[] files;
        try { files = FontCatalog.ReadDirectory(font); }
        catch (ConversionException)
        {
            throw new ApiException("font_invalid", "无法读取字体目录或子目录。", "fontDirectory");
        }
        if (files.Length > 0)
        {
            var allowed = await auth.CheckUserAclBatchAsync(files, false, userId, cancellationToken);
            if (files.Any(file => !allowed.Contains(file)))
                throw new ApiException("font_invalid", actor + "对字体目录中的字体文件没有读权限。", "fontDirectory");
        }
        if (requireFonts && files.Length == 0)
            throw new ApiException("font_empty", "字体目录中没有 TTF、OTF 或 TTC 字体。", "fontDirectory");
        return font;
    }

    public async Task<string> ValidateSourceFileAsync(string path, IReadOnlyList<string> roots, int? userId, CancellationToken cancellationToken)
    {
        AppSettings settings = store.LoadSettings();
        return await ValidateSourceFileAsync(path, roots, settings, userId, cancellationToken);
    }

    async Task<string> ValidateSourceFileAsync(string path, IReadOnlyList<string> roots, AppSettings settings, int? userId, CancellationToken cancellationToken)
        => await auth.RequireSourceFileAsync(path, roots, settings.SourceDirectories ?? new List<string>(), userId, cancellationToken);

    public async Task<string> ValidateReadableDirectoryAsync(string? path, string field, int? userId, CancellationToken cancellationToken)
    {
        var roots = await auth.GetAuthorizedRootsAsync(false, cancellationToken);
        if (string.IsNullOrWhiteSpace(path)) throw new ApiException("path_required", "目录路径不能为空。", field);
        string full = auth.RequireExistingDirectory(path, roots);
        if (!await auth.CheckUserAclAsync(full, false, userId, cancellationToken))
            throw new ApiException("path_not_authorized", "当前管理员没有该目录的读权限：" + full, field);
        return full;
    }

    public async Task<string> ValidateMuxSourceFileAsync(string? path, string extension, IReadOnlyList<string> roots, int? userId, string field, CancellationToken cancellationToken, bool requireWrite = false)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ApiException("path_required", "文件路径不能为空。", field);
        string full = auth.RequireExistingFile(path, roots);
        if (OutputPublisher.IsSymbolicLink(full))
            throw new ApiException("path_symlink", "文件不能是符号链接：" + full, field);
        if (!Path.GetExtension(full).Equals(extension, StringComparison.OrdinalIgnoreCase))
            throw new ApiException("source_invalid", $"文件后缀必须是 {extension}：" + full, field);
        if (extension.Equals(".mkv", StringComparison.OrdinalIgnoreCase) && full.EndsWith(".partial.mkv", StringComparison.OrdinalIgnoreCase))
            throw new ApiException("source_invalid", "不能使用未完成的 .partial.mkv 文件：" + full, field);
        if (!await auth.CheckUserAclAsync(full, requireWrite, userId, cancellationToken))
            throw new ApiException("source_not_authorized", requireWrite ? "当前管理员没有该文件的读写权限：" + full : "当前管理员没有该文件的读权限：" + full, field);
        return full;
    }

    public async Task<(string Video, string Directory)> ValidateMuxOverwriteTargetAsync(string? path, IReadOnlyList<string> roots, int? userId, string field, CancellationToken cancellationToken)
    {
        string video = await ValidateMuxSourceFileAsync(path, ".mkv", roots, userId, field, cancellationToken, requireWrite: true);
        string? parent = Path.GetDirectoryName(video);
        if (string.IsNullOrEmpty(parent))
            throw new ApiException("source_invalid", "源视频所在目录无效：" + video, field);
        string directory = auth.RequireExistingDirectory(parent, roots);
        if (OutputPublisher.IsSymbolicLink(directory))
            throw new ApiException("path_symlink", "源视频所在目录不能是符号链接：" + directory, field);
        if (!await auth.CheckUserAclAsync(directory, true, userId, cancellationToken))
            throw new ApiException("output_not_writable", "当前管理员对源视频所在目录没有读写权限：" + directory, field);
        await auth.ProbeWriteAsync(directory, cancellationToken);
        return (video, directory);
    }

    public async Task<(IReadOnlyList<string> Roots, string Output)> ValidateMuxOutputAsync(string? outputDirectory, int? userId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(outputDirectory)) throw new ApiException("output_required", "请选择输出目录。", "outputDirectory");
        var roots = await auth.GetAuthorizedRootsAsync(false, cancellationToken);
        string output = auth.RequireExistingDirectory(outputDirectory, roots);
        if (!await auth.CheckUserAclAsync(output, true, userId, cancellationToken))
            throw new ApiException("output_not_writable", "当前管理员对输出目录没有写权限。", "outputDirectory");
        await auth.ProbeWriteAsync(output, cancellationToken);
        return (roots, output);
    }

    public Task<string> EnsureMuxOutputDirectoryAsync(string outputDirectory, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string parent = auth.NormalizePath(outputDirectory);
        string muxDirectory = Path.Combine(parent, "已封装");
        if (OutputPublisher.IsSymbolicLink(muxDirectory) || File.Exists(muxDirectory))
            throw new ApiException("output_invalid", "“已封装”子目录位置无效或为符号链接：" + muxDirectory, "outputDirectory");
        if (!Directory.Exists(muxDirectory))
        {
            try { Directory.CreateDirectory(muxDirectory); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                throw new ApiException("output_not_writable", "无法创建“已封装”子目录：" + muxDirectory, "outputDirectory");
            }
        }
        if (OutputPublisher.IsSymbolicLink(muxDirectory) || !Directory.Exists(muxDirectory))
            throw new ApiException("output_invalid", "“已封装”子目录位置无效或为符号链接：" + muxDirectory, "outputDirectory");
        return Task.FromResult(muxDirectory);
    }

    public async Task RevalidateAsync(JobRecord job, CancellationToken cancellationToken)
    {
        if (job == null) throw new ApiException("job_invalid", "任务无效。");
        cancellationToken.ThrowIfCancellationRequested();
        if (JobKinds.IsMux(job))
        {
            await RevalidateMuxAsync(job, cancellationToken);
            return;
        }
        int? uid = auth.GetCurrentUserId() ?? job.SubmitterUid;
        if (!auth.IsDevelopment && uid is null)
            throw new ApiException("submitter_uid_missing", "旧任务缺少提交者用户标识，无法重新校验权限，请重新提交任务。");
        ConversionRunner.ValidateOptions(job.Options ?? new JobOptions());
        RequestValidation.ValidateFontReplacements(job.FontReplacements);

        var roots = await auth.GetAuthorizedRootsAsync(true, cancellationToken);
        AppSettings settings = store.LoadSettings();
        _ = await ValidateSourceFileAsync(job.SourcePath, roots, settings, uid, cancellationToken);

        string output = auth.RequireExistingDirectory(job.OutputDirectory, roots);
        if (!await auth.CheckUserAclAsync(output, true, uid, cancellationToken))
            throw new ApiException("output_not_writable", "提交者当前对输出目录没有写权限。", "outputDirectory");
        await auth.ProbeWriteAsync(output, cancellationToken);

        if (!string.IsNullOrWhiteSpace(job.FontDirectory))
            _ = await ValidateFontDirectoryAsync(job.FontDirectory, roots, uid, true, true, cancellationToken);
    }

    async Task RevalidateMuxAsync(JobRecord job, CancellationToken cancellationToken)
    {
        _ = MuxLanguages.Resolve(job.MuxLanguage);
        int? uid = job.SubmitterUid;
        if (!auth.IsDevelopment && uid is null)
            throw new ApiException("submitter_uid_missing", "封装任务缺少提交者用户标识，无法重新校验权限，请重新提交任务。");
        if (string.IsNullOrWhiteSpace(job.SubtitlePath))
            throw new ApiException("subtitle_required", "封装任务缺少字幕文件。", "subtitlePath");
        var roots = await auth.GetAuthorizedRootsAsync(true, cancellationToken);
        if (job.OverwriteOriginal)
        {
            var (video, _) = await ValidateMuxOverwriteTargetAsync(job.SourcePath, roots, uid, "sourcePath", cancellationToken);
            _ = await ValidateMuxSourceFileAsync(job.SubtitlePath, ".sup", roots, uid, "subtitlePath", cancellationToken);
            MuxSourceSnapshot.RequireUnchanged(job, video);
            return;
        }
        _ = await ValidateMuxSourceFileAsync(job.SourcePath, ".mkv", roots, uid, "sourcePath", cancellationToken);
        _ = await ValidateMuxSourceFileAsync(job.SubtitlePath, ".sup", roots, uid, "subtitlePath", cancellationToken);
        string output = auth.RequireExistingDirectory(job.OutputDirectory, roots);
        if (!await auth.CheckUserAclAsync(output, true, uid, cancellationToken))
            throw new ApiException("output_not_writable", "提交者当前对输出目录没有写权限。", "outputDirectory");
        await auth.ProbeWriteAsync(output, cancellationToken);
        string muxDirectory = await EnsureMuxOutputDirectoryAsync(output, cancellationToken);
        string muxFull = auth.RequireExistingDirectory(muxDirectory, roots);
        if (!await auth.CheckUserAclAsync(muxFull, true, uid, cancellationToken))
            throw new ApiException("output_not_writable", "提交者当前对“已封装”子目录没有写权限。", "outputDirectory");
        await auth.ProbeWriteAsync(muxFull, cancellationToken);
    }

    async Task<List<string>> ValidateAsync(AppSettings settings, IReadOnlyList<string> roots, CancellationToken cancellationToken, bool probeWrites)
    {
        var issues = new List<string>();
        var seenSources = new HashSet<string>(AppPaths.PathComparer);
        foreach (string? source in settings.SourceDirectories ?? new List<string>())
        {
            if (source != null && !seenSources.Add(source)) continue;
            try
            {
                string full = auth.RequireExistingDirectory(source ?? "", roots);
                if (!await auth.CheckUserAclAsync(full, false, cancellationToken))
                    issues.Add("字幕目录：当前管理员没有读权限：" + full);
            }
            catch (ApiException ex) when (ex.Code is not ("auth_unavailable" or "acl_unavailable"))
            {
                issues.Add("字幕目录：" + ex.Message);
            }
        }
        if (!string.IsNullOrWhiteSpace(settings.OutputDirectory))
        {
            try
            {
                string full = auth.RequireExistingDirectory(settings.OutputDirectory, roots);
                if (!await auth.CheckUserAclAsync(full, true, cancellationToken))
                    issues.Add("输出目录：当前管理员没有写权限：" + full);
                else if (probeWrites)
                {
                    try { await auth.ProbeWriteAsync(full, cancellationToken); }
                    catch (ApiException ex) when (ex.Code is not ("auth_unavailable" or "acl_unavailable"))
                    { issues.Add("输出目录：" + ex.Message); }
                }
            }
            catch (ApiException ex) when (ex.Code is not ("auth_unavailable" or "acl_unavailable"))
            {
                issues.Add("输出目录：" + ex.Message);
            }
        }
        if (!string.IsNullOrWhiteSpace(settings.FontDirectory))
        {
            try
            {
                string full = auth.RequireExistingDirectory(settings.FontDirectory, roots);
                if (!await auth.CheckUserAclAsync(full, false, cancellationToken))
                    issues.Add("字体目录：当前管理员没有读权限：" + full);
            }
            catch (ApiException ex) when (ex.Code is not ("auth_unavailable" or "acl_unavailable"))
            {
                issues.Add("字体目录：" + ex.Message);
            }
        }
        return issues;
    }

    static bool HasFontFiles(string directory)
    {
        try
        {
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint
            };
            return Directory.EnumerateFiles(directory, "*", options)
                .Any(file => new[] { ".ttf", ".otf", ".ttc" }.Contains(Path.GetExtension(file).ToLowerInvariant()));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public bool HasBuiltinFonts()
    {
        try
        {
            return Directory.Exists(paths.BuiltinFontDirectory) && HasFontFiles(paths.BuiltinFontDirectory);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Unable to inspect built-in fonts");
            return false;
        }
    }
}
