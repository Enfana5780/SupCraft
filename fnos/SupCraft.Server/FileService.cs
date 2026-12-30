namespace SupCraft.Server;

public sealed record SourceFile(string Path, string Name, long Size, DateTimeOffset Modified);

public sealed class FileService
{
    const int MaxDepth = 6;
    const int MaxFiles = 2000;
    readonly StateStore store;
    readonly AuthService auth;

    public FileService(StateStore store, AuthService auth)
    {
        this.store = store;
        this.auth = auth;
    }

    public async Task<IReadOnlyList<string>> ListFoldersAsync(string? path, CancellationToken cancellationToken)
    {
        var roots = await auth.GetAuthorizedRootsAsync(false, cancellationToken);
        if (string.IsNullOrWhiteSpace(path)) return roots;
        string full = auth.RequireExistingDirectory(path, roots);
        if (!await auth.CheckUserAclAsync(full, false, cancellationToken))
            throw new ApiException("path_not_authorized", "当前管理员没有该目录的读权限：" + full);
        var children = new List<string>();
        try
        {
            var options = new EnumerationOptions
            {
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint,
                ReturnSpecialDirectories = false
            };
            foreach (DirectoryInfo entry in new DirectoryInfo(full).EnumerateDirectories("*", options))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (entry.Name.StartsWith('.')) continue;
                if (entry.LinkTarget != null) continue;
                if ((entry.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                children.Add(entry.FullName);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        if (children.Count == 0) return [];
        var allowed = await auth.CheckUserAclBatchAsync(children, false, cancellationToken);
        return children
            .Where(allowed.Contains)
            .OrderBy(child => child, AppPaths.PathComparer)
            .ToArray();
    }

    public async Task<IReadOnlyList<SourceFile>> ListAsync(string? path, CancellationToken cancellationToken)
    {
        AppSettings settings = store.LoadSettings();
        var roots = await auth.GetAuthorizedRootsAsync(false, cancellationToken);
        IReadOnlyList<string> requested = string.IsNullOrWhiteSpace(path) ? (settings.SourceDirectories ?? new List<string>()) : new List<string> { path! };
        if (requested.Count == 0) throw new ApiException("source_required", "请先添加字幕目录。", "source");

        var configured = new List<string>();
        foreach (string? source in settings.SourceDirectories ?? new List<string>())
        {
            try
            {
                string full = auth.RequireExistingDirectory(source ?? "", roots);
                if (!configured.Contains(full, AppPaths.PathComparer)) configured.Add(full);
            }
            catch (ApiException) { }
        }

        var requestedDirectories = new List<string>();
        var seen = new HashSet<string>(AppPaths.PathComparer);
        foreach (string raw in requested)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string full = auth.RequireExistingDirectory(raw, roots);
            if (!configured.Any(directory => auth.IsAuthorized(full, [directory])))
                throw new ApiException("source_not_authorized", "目录不是已授权的字幕目录：" + full, "source");
            if (seen.Add(full)) requestedDirectories.Add(full);
        }

        var readable = await auth.CheckUserAclBatchAsync(requestedDirectories, false, cancellationToken);
        foreach (string directory in requestedDirectories)
        {
            if (!readable.Contains(directory))
                throw new ApiException("path_not_authorized", "当前管理员没有该目录的读权限：" + directory, "source");
        }

        var results = new List<SourceFile>();
        foreach (string directory in requestedDirectories)
            await CollectAsync(directory, 0, results, cancellationToken);
        return results
            .GroupBy(file => file.Path, AppPaths.PathComparer)
            .Select(group => group.First())
            .OrderBy(file => file.Path, AppPaths.PathComparer)
            .Take(MaxFiles)
            .ToArray();
    }

    async Task CollectAsync(string directory, int depth, List<SourceFile> results, CancellationToken cancellationToken)
    {
        if (depth > MaxDepth || results.Count >= MaxFiles) return;
        cancellationToken.ThrowIfCancellationRequested();
        var subdirectories = new List<DirectoryInfo>();
        var files = new List<FileInfo>();
        try
        {
            var options = new EnumerationOptions
            {
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint,
                ReturnSpecialDirectories = false
            };
            foreach (FileSystemInfo entry in new DirectoryInfo(directory).EnumerateFileSystemInfos("*", options))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (entry.LinkTarget != null) continue;
                if ((entry.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                if (entry is DirectoryInfo child)
                {
                    if (child.Name.StartsWith('.') || child.Name.Equals(".supcraft-tmp", StringComparison.OrdinalIgnoreCase)) continue;
                    subdirectories.Add(child);
                }
                else if (entry is FileInfo file && file.Extension.Equals(".ass", StringComparison.OrdinalIgnoreCase))
                {
                    files.Add(file);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return; }

        var candidates = new List<string>(subdirectories.Count + files.Count);
        foreach (DirectoryInfo child in subdirectories) candidates.Add(child.FullName);
        foreach (FileInfo file in files) candidates.Add(file.FullName);
        if (candidates.Count == 0) return;
        var allowed = await auth.CheckUserAclBatchAsync(candidates, false, cancellationToken);

        foreach (FileInfo file in files)
        {
            if (results.Count >= MaxFiles) break;
            if (!allowed.Contains(file.FullName)) continue;
            try { results.Add(new SourceFile(file.FullName, file.Name, file.Length, file.LastWriteTime)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        foreach (DirectoryInfo child in subdirectories)
        {
            if (results.Count >= MaxFiles) break;
            if (!allowed.Contains(child.FullName)) continue;
            await CollectAsync(child.FullName, depth + 1, results, cancellationToken);
        }
    }
}
