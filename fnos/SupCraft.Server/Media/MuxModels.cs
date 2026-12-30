namespace SupCraft.Server;

public sealed record MediaListRequest
{
    public string? Directory { get; init; }
    public string? Extension { get; init; }
}

public sealed record MediaSupRequest
{
    public string? Path { get; init; }
}

public sealed record MuxMatchRequest
{
    public string? VideoDirectory { get; init; }
    public string? SubtitleDirectory { get; init; }
}

public sealed record MuxMatchRow(SourceFile Video, string? SubtitlePath, string Match, IReadOnlyList<string> Candidates);
public sealed record MuxMatchResult(IReadOnlyList<SourceFile> Subtitles, IReadOnlyList<MuxMatchRow> Rows);

public sealed record MuxJobPair
{
    public string? VideoPath { get; init; }
    public string? SubtitlePath { get; init; }
}

public sealed record MuxJobsRequest
{
    public List<MuxJobPair>? Pairs { get; init; }
    public string? OutputDirectory { get; init; }
    public string? MuxLanguage { get; init; }
    public bool OverwriteOriginal { get; init; }
}

public static class MuxLimits
{
    public const long MaxSupBytes = 512L * 1024 * 1024;
}
