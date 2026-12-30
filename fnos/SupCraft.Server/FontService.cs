using SupCraft.Core;

namespace SupCraft.Server;

public sealed class FontService
{
    readonly AppPaths paths;
    readonly AuthService auth;
    readonly WorkspaceService workspace;

    public FontService(AppPaths paths, AuthService auth, WorkspaceService workspace)
    {
        this.paths = paths;
        this.auth = auth;
        this.workspace = workspace;
    }

    public async Task<FontAnalysisResult> AnalyzeAsync(IReadOnlyList<string> sourcePaths, string? fontDirectory, bool useBuiltinFallback, CancellationToken cancellationToken)
    {
        if (sourcePaths == null || sourcePaths.Count == 0) throw new ApiException("source_required", "请选择至少一个字幕文件。", "sourcePaths");
        var roots = await auth.GetAuthorizedRootsAsync(false, cancellationToken);
        string? font = null;
        int? userId = auth.GetCurrentUserId();
        if (!string.IsNullOrWhiteSpace(fontDirectory))
            font = await workspace.ValidateFontDirectoryAsync(fontDirectory, roots, userId, false, false, cancellationToken);
        string[] extra = useBuiltinFallback && workspace.HasBuiltinFonts() ? [paths.BuiltinFontDirectory] : [];
        var catalog = FontCatalog.Create(font, extra);
        var statuses = new Dictionary<string, FontStatus>(StringComparer.OrdinalIgnoreCase);
        var errors = new List<string>();
        var validated = new List<string>();
        var seen = new HashSet<string>(AppPaths.PathComparer);
        foreach (string? source in sourcePaths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                string full = await workspace.ValidateSourceFileAsync(source ?? "", roots, userId, cancellationToken);
                if (seen.Add(full)) validated.Add(full);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (ApiException ex) when (ex.Code is not ("auth_unavailable" or "acl_unavailable"))
            {
                string display = string.IsNullOrWhiteSpace(source) ? "字幕文件" : source;
                errors.Add(display + "：" + ex.Message);
            }
        }

        int fileCount = 0;
        foreach (string full in validated)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var document = AssFontDocument.Read(full);
                fileCount++;
                foreach (var group in document.References.GroupBy(reference => AssFontDocument.Key(reference.Name), StringComparer.OrdinalIgnoreCase))
                {
                    var reference = group.First();
                    string key = AssFontDocument.Key(reference.Name);
                    if (!statuses.TryGetValue(key, out var status))
                    {
                        status = new FontStatus(reference.Name, catalog.Available(reference.Name), []);
                        statuses[key] = status;
                    }
                    status.Usages.Add(new FontUsage(full, reference.Line, reference.Style, reference.Inline));
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                errors.Add(full + "：" + ex.Message);
            }
        }
        var fonts = statuses.Values.OrderBy(fontStatus => fontStatus.Name, StringComparer.OrdinalIgnoreCase).ToList();
        var available = catalog.FamilyNames.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).Take(5000).ToList();
        return new FontAnalysisResult(fileCount, fonts.Count, fonts.Count(fontStatus => !fontStatus.Available), fonts, available, errors);
    }
}
