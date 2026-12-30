using System.Globalization;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;

namespace SupCraft.Server;

public sealed class AuthService
{
    const string ApiSocket = "/var/run/trim_open_gateway_apiscope.socket";
    const int AclBatchSize = 100;
    readonly AppPaths paths;
    readonly ILogger<AuthService> logger;
    readonly IHttpContextAccessor httpContext;

    public AuthService(AppPaths paths, ILogger<AuthService> logger, IHttpContextAccessor httpContext)
    {
        this.paths = paths;
        this.logger = logger;
        this.httpContext = httpContext;
    }

    public bool IsDevelopment => paths.IsDevelopment;

    public bool IsAdmin(HttpContext context)
    {
        if (paths.IsDevelopment) return true;
        string admin = context.Request.Headers["X-Trim-Isadmin"].FirstOrDefault() ?? "";
        if (!string.Equals(admin, "true", StringComparison.OrdinalIgnoreCase)) return false;
        return ParseUserId(context) is not null;
    }

    public int? GetCurrentUserId() => ParseUserId(httpContext.HttpContext);

    static int? ParseUserId(HttpContext? context)
    {
        if (context == null) return null;
        string? value = context.Request.Headers["X-Trim-Userid"].FirstOrDefault();
        if (string.IsNullOrEmpty(value)) return null;
        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int uid) && uid >= 0 ? uid : null;
    }

    public bool TryGetGatewayConfiguration(out string error)
    {
        error = "";
        if (paths.IsDevelopment) return true;
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("TRIM_API_TOKEN")))
        {
            error = "未配置 fnOS 网关令牌，已拒绝访问。";
            return false;
        }
        if (!File.Exists(ApiSocket))
        {
            error = "未连接到 fnOS 网关，已拒绝访问。";
            return false;
        }
        return true;
    }

    public async Task<IReadOnlyList<string>> GetAuthorizedRootsAsync(bool refresh, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _ = refresh;
        if (paths.IsDevelopment)
        {
            var devRoots = new HashSet<string>(AppPaths.PathComparer);
            foreach (string value in paths.DevRoots)
            {
                try { devRoots.Add(NormalizePath(value)); }
                catch (ApiException ex) { logger.LogWarning("Ignoring invalid SUPCRAFT_DEV_ROOTS entry: {Reason}", ex.Message); }
            }
            return devRoots.OrderBy(value => value, AppPaths.PathComparer).ToArray();
        }

        if (!TryGetGatewayConfiguration(out string gatewayError))
            throw new ApiException("auth_unavailable", gatewayError);
        string token = Environment.GetEnvironmentVariable("TRIM_API_TOKEN")!;
        try
        {
            var roots = new HashSet<string>(AppPaths.PathComparer);
            foreach (string value in await QuerySharedPathsAsync(token, cancellationToken))
                roots.Add(NormalizePath(value));
            return roots.OrderBy(value => value, AppPaths.PathComparer).ToArray();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Unable to query fnOS shared access paths");
            throw new ApiException("auth_unavailable", "fnOS 网关返回异常，无法获取授权目录，已拒绝访问。");
        }
    }

    async Task<string[]> QuerySharedPathsAsync(string token, CancellationToken cancellationToken)
    {
        using var document = await PostAsync(token, new
        {
            reqId = Guid.NewGuid().ToString("N"),
            req = "trim.file.getSharedAccessibleFolders",
            appName = "supcraft",
            data = new { }
        }, cancellationToken);
        var root = document.RootElement;
        if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object
            || !data.TryGetProperty("paths", out var pathsElement) || pathsElement.ValueKind != JsonValueKind.Array)
            throw new InvalidOperationException("getSharedAccessibleFolders response is missing data.paths array");
        var values = new List<string>();
        foreach (var item in pathsElement.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String) throw new InvalidOperationException("getSharedAccessibleFolders paths must be strings");
            string? value = item.GetString();
            if (string.IsNullOrWhiteSpace(value)) throw new InvalidOperationException("getSharedAccessibleFolders contains an empty path");
            values.Add(value);
        }
        return values.ToArray();
    }

    public Task<bool> CheckUserAclAsync(string path, bool writable, CancellationToken cancellationToken)
        => CheckUserAclAsync(path, writable, GetCurrentUserId(), cancellationToken);

    public async Task<bool> CheckUserAclAsync(string path, bool writable, int? userId, CancellationToken cancellationToken)
    {
        string normalized = NormalizePath(path);
        var allowed = await CheckUserAclBatchAsync([normalized], writable, userId, cancellationToken);
        return allowed.Contains(normalized);
    }

    public Task<IReadOnlySet<string>> CheckUserAclBatchAsync(IReadOnlyList<string> paths, bool writable, CancellationToken cancellationToken)
        => CheckUserAclBatchAsync(paths, writable, GetCurrentUserId(), cancellationToken);

    public async Task<IReadOnlySet<string>> CheckUserAclBatchAsync(IReadOnlyList<string> paths, bool writable, int? userId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var normalized = new List<string>();
        var seen = new HashSet<string>(AppPaths.PathComparer);
        foreach (string path in paths ?? Array.Empty<string>())
        {
            string full = NormalizePath(path);
            if (seen.Add(full)) normalized.Add(full);
        }
        if (normalized.Count == 0) return new HashSet<string>(AppPaths.PathComparer);
        if (this.paths.IsDevelopment) return new HashSet<string>(normalized, AppPaths.PathComparer);

        if (!TryGetGatewayConfiguration(out string gatewayError))
            throw new ApiException("auth_unavailable", gatewayError);
        if (userId is null)
            throw new ApiException("auth_unavailable", "缺少管理员用户标识，无法校验目录权限，已拒绝访问。");
        string token = Environment.GetEnvironmentVariable("TRIM_API_TOKEN")!;
        var allowed = new HashSet<string>(AppPaths.PathComparer);

        foreach (string[] batch in normalized.Chunk(AclBatchSize))
        {
            cancellationToken.ThrowIfCancellationRequested();
            JsonDocument document;
            try
            {
                document = await PostAsync(token, new
                {
                    reqId = Guid.NewGuid().ToString("N"),
                    req = "trim.file.checkUserACL",
                    appName = "supcraft",
                    data = new { uid = userId.Value, path = batch }
                }, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Unable to check fnOS ACL for {Count} path(s)", batch.Length);
                throw new ApiException("acl_unavailable", "fnOS 网关权限校验失败或返回异常，已拒绝访问。");
            }

            using (document)
            {
                try
                {
                    if (!document.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
                        throw new InvalidOperationException("checkUserACL data is not an array");
                    var items = new List<(string Path, bool Readable, bool Writable)>();
                    foreach (var item in data.EnumerateArray())
                    {
                        if (item.ValueKind != JsonValueKind.Object
                            || !item.TryGetProperty("path", out var itemPath) || itemPath.ValueKind != JsonValueKind.String
                            || !item.TryGetProperty("readable", out var readableValue)
                            || (readableValue.ValueKind != JsonValueKind.True && readableValue.ValueKind != JsonValueKind.False))
                            throw new InvalidOperationException("checkUserACL item is missing path/readable");
                        bool canWrite = false;
                        if (writable)
                        {
                            if (!item.TryGetProperty("writable", out var writableValue)
                                || (writableValue.ValueKind != JsonValueKind.True && writableValue.ValueKind != JsonValueKind.False))
                                throw new InvalidOperationException("checkUserACL item is missing writable");
                            canWrite = writableValue.GetBoolean();
                        }
                        items.Add((NormalizeForComparison(itemPath.GetString() ?? ""), readableValue.GetBoolean(), canWrite));
                    }
                    foreach (string requested in batch)
                    {
                        foreach (var item in items)
                        {
                            if (!string.Equals(item.Path, requested, AppPaths.PathComparison)) continue;
                            if (item.Readable && (!writable || item.Writable)) allowed.Add(requested);
                            break;
                        }
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Invalid checkUserACL response from fnOS gateway");
                    throw new ApiException("acl_unavailable", "fnOS 网关权限校验返回异常，已拒绝访问。");
                }
            }
        }
        return allowed;
    }

    static string NormalizeForComparison(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new InvalidOperationException("ACL response contains an empty path");
        string raw = path.Trim();
        if (!Path.IsPathFullyQualified(raw)) throw new InvalidOperationException("ACL response contains a relative path");
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(raw));
    }

    async Task<JsonDocument> PostAsync(string token, object body, CancellationToken cancellationToken)
    {
        using var handler = new SocketsHttpHandler
        {
            ConnectCallback = async (_, cancel) =>
            {
                var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                try
                {
                    await socket.ConnectAsync(new UnixDomainSocketEndPoint(ApiSocket), cancel);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            }
        };
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(10) };
        using var request = new HttpRequestMessage(HttpMethod.Post, "http://localhost/api/v1/trimapp")
        {
            Content = JsonContent.Create(body)
        };
        request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        using var response = await client.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidOperationException("fnOS API returned an invalid response");
        if (!root.TryGetProperty("code", out var code) || code.ValueKind != JsonValueKind.Number
            || !code.TryGetInt32(out int codeValue) || codeValue != 0)
        {
            string message = root.TryGetProperty("msg", out var msg) && msg.ValueKind == JsonValueKind.String
                ? msg.GetString() ?? "" : "";
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(message) ? "fnOS API returned an error" : message);
        }
        return JsonDocument.Parse(root.GetRawText());
    }

    public string NormalizePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ApiException("path_required", "目录路径不能为空。");
        string raw = path.Trim();
        if (raw.IndexOf('\0') >= 0) throw new ApiException("path_invalid", "路径包含非法字符。");
        if (!Path.IsPathFullyQualified(raw))
            throw new ApiException("path_invalid", "路径必须是绝对路径，不能是相对路径。");
        foreach (string part in raw.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries))
        {
            if (part is "." or "..") throw new ApiException("path_invalid", "路径不能包含 . 或 ..。");
        }
        string full;
        try { full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(raw)); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new ApiException("path_invalid", "路径格式无效。");
        }
        string? root = Path.GetPathRoot(full);
        if (string.IsNullOrEmpty(root) || string.Equals(full, Path.TrimEndingDirectorySeparator(root), AppPaths.PathComparison))
            throw new ApiException("path_invalid", "不能使用文件系统根目录。");
        string current = root;
        foreach (string part in full[root.Length..].Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            if (IsSymbolicLink(current))
                throw new ApiException("path_symlink", "路径不能包含符号链接或重解析点。");
        }
        return full;
    }

    static bool IsSymbolicLink(string path)
    {
        try
        {
            FileAttributes attributes;
            try { attributes = File.GetAttributes(path); }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
            if ((attributes & FileAttributes.ReparsePoint) != 0) return true;
            if (new FileInfo(path).LinkTarget != null) return true;
            if (Directory.Exists(path) && new DirectoryInfo(path).LinkTarget != null) return true;
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    public bool IsAuthorized(string path, IReadOnlyList<string> roots)
    {
        string candidate;
        try { candidate = NormalizePath(path); }
        catch (ApiException) { return false; }
        foreach (string root in roots)
        {
            string normalizedRoot;
            try { normalizedRoot = NormalizePath(root); }
            catch (ApiException) { continue; }
            if (string.Equals(candidate, normalizedRoot, AppPaths.PathComparison)) return true;
            if (candidate.StartsWith(normalizedRoot + Path.DirectorySeparatorChar, AppPaths.PathComparison)) return true;
        }
        return false;
    }

    public string RequireExistingDirectory(string path, IReadOnlyList<string> roots)
    {
        string full = NormalizePath(path);
        if (!IsAuthorized(full, roots)) throw new ApiException("path_not_authorized", "目录未授权：" + full);
        if (!Directory.Exists(full)) throw new ApiException("path_missing", "目录不存在：" + full);
        return full;
    }

    public string RequireExistingFile(string path, IReadOnlyList<string> roots)
    {
        string full = NormalizePath(path);
        if (!IsAuthorized(full, roots)) throw new ApiException("path_not_authorized", "文件未授权：" + full);
        if (!File.Exists(full)) throw new ApiException("path_missing", "文件不存在：" + full);
        return full;
    }

    public async Task<string> RequireDirectoryAsync(string path, IReadOnlyList<string> roots, bool mustExist, bool writable, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _ = mustExist;
        string full = RequireExistingDirectory(path, roots);
        if (writable && !await CheckUserAclAsync(full, true, cancellationToken))
            throw new ApiException("path_not_writable", "当前管理员对目录没有写权限：" + full);
        return full;
    }

    public async Task<string> RequireSourceFileAsync(string path, IReadOnlyList<string> roots, IReadOnlyList<string> sourceDirectories, int? userId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string full = RequireExistingFile(path, roots);
        if (!full.EndsWith(".ass", StringComparison.OrdinalIgnoreCase))
            throw new ApiException("source_invalid", "字幕文件不是 ASS 文件：" + full);
        bool insideSourceDirectory = false;
        foreach (string? configured in sourceDirectories ?? Array.Empty<string>())
        {
            string directory;
            try { directory = NormalizePath(configured ?? ""); }
            catch (ApiException) { continue; }
            if (!IsAuthorized(directory, roots)) continue;
            if (IsAuthorized(full, [directory])) { insideSourceDirectory = true; break; }
        }
        if (!insideSourceDirectory)
            throw new ApiException("source_not_authorized", "字幕文件不在已设置且授权的字幕目录内：" + full);
        if (!await CheckUserAclAsync(full, false, userId, cancellationToken))
            throw new ApiException("source_not_authorized", "当前管理员没有该字幕文件的读权限：" + full);
        return full;
    }

    public async Task ProbeWriteAsync(string directory, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string probe = Path.Combine(directory, ".supcraft-write-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            await File.WriteAllTextAsync(probe, "ok", cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            throw new ApiException("path_not_writable", "目录不可写：" + directory);
        }
        finally
        {
            try { if (File.Exists(probe)) File.Delete(probe); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}

public sealed class ApiException(string code, string message, string? field = null) : Exception(message)
{
    public string Code { get; } = code;
    public string? Field { get; } = field;
}
