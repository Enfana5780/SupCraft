namespace SupCraft.Server;

public sealed class MuxMediaService
{
    const int MaxFiles = 2000;
    const int AclBatchSize = 200;
    readonly AuthService auth;
    readonly WorkspaceService workspace;

    public MuxMediaService(AuthService auth, WorkspaceService workspace)
    {
        this.auth = auth;
        this.workspace = workspace;
    }

    public async Task<IReadOnlyList<SourceFile>> ListAsync(MediaListRequest request, CancellationToken cancellationToken)
    {
        if (request == null) throw new ApiException("body_required", "请求体不能为空。");
        string extension = (request.Extension ?? "").Trim().ToLowerInvariant();
        if (extension is not ("sup" or "mkv"))
            throw new ApiException("extension_invalid", "扩展名必须是 sup 或 mkv。", "extension");
        int? uid = auth.GetCurrentUserId();
        string directory = await workspace.ValidateReadableDirectoryAsync(request.Directory, "directory", uid, cancellationToken);
        return await ListDirectoryAsync(directory, extension, uid, cancellationToken);
    }

    public async Task<string> ValidateSupAsync(string? path, CancellationToken cancellationToken)
    {
        int? uid = auth.GetCurrentUserId();
        var roots = await auth.GetAuthorizedRootsAsync(false, cancellationToken);
        return await workspace.ValidateMuxSourceFileAsync(path, ".sup", roots, uid, "path", cancellationToken);
    }

    public async Task<MuxMatchResult> MatchAsync(MuxMatchRequest request, CancellationToken cancellationToken)
    {
        if (request == null) throw new ApiException("body_required", "请求体不能为空。");
        int? uid = auth.GetCurrentUserId();
        string videoDirectory = await workspace.ValidateReadableDirectoryAsync(request.VideoDirectory, "videoDirectory", uid, cancellationToken);
        string subtitleDirectory = await workspace.ValidateReadableDirectoryAsync(request.SubtitleDirectory, "subtitleDirectory", uid, cancellationToken);
        var videos = await ListDirectoryAsync(videoDirectory, "mkv", uid, cancellationToken);
        var subtitles = await ListDirectoryAsync(subtitleDirectory, "sup", uid, cancellationToken);
        return new MuxMatchResult(subtitles, MuxMatcher.Match(videos, subtitles));
    }

    async Task<IReadOnlyList<SourceFile>> ListDirectoryAsync(string directory, string extension, int? uid, CancellationToken cancellationToken)
    {
        var candidates = new List<FileInfo>();
        try
        {
            var options = new EnumerationOptions
            {
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint,
                ReturnSpecialDirectories = false,
                RecurseSubdirectories = false
            };
            foreach (FileInfo file in new DirectoryInfo(directory).EnumerateFiles("*", options))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (file.Name.StartsWith('.')) continue;
                if (file.LinkTarget != null) continue;
                FileAttributes attributes;
                try { attributes = file.Attributes; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }
                if ((attributes & (FileAttributes.ReparsePoint | FileAttributes.Hidden)) != 0) continue;
                if (!file.Extension.Equals("." + extension, StringComparison.OrdinalIgnoreCase)) continue;
                if (extension == "mkv" && file.Name.EndsWith(".partial.mkv", StringComparison.OrdinalIgnoreCase)) continue;
                candidates.Add(file);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }

        var sorted = candidates.OrderBy(file => file.FullName, AppPaths.PathComparer).ToList();
        var results = new List<SourceFile>(Math.Min(MaxFiles, sorted.Count));
        for (int offset = 0; offset < sorted.Count && results.Count < MaxFiles; offset += AclBatchSize)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var batch = sorted.GetRange(offset, Math.Min(AclBatchSize, sorted.Count - offset));
            var allowed = await auth.CheckUserAclBatchAsync(batch.Select(file => file.FullName).ToList(), false, uid, cancellationToken);
            foreach (FileInfo file in batch)
            {
                if (results.Count >= MaxFiles) break;
                if (!allowed.Contains(file.FullName)) continue;
                try { results.Add(new SourceFile(file.FullName, file.Name, file.Length, file.LastWriteTime)); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
        return results;
    }
}
