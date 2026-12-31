using SupCraft.Core;
using System.Text.Json.Serialization;

namespace SupCraft.Server;

public sealed record AppSettings
{
    public List<string> SourceDirectories { get; init; } = [];
    public string? OutputDirectory { get; init; }
    public string? FontDirectory { get; init; }
    public bool UseBuiltinFallback { get; init; } = true;
}

public sealed record JobOptions
{
    public int Height { get; init; } = 1080;
    public double FrameRate { get; init; } = 23.976;
    public string Format { get; init; } = "sup";
    public string Language { get; init; } = "zho";
    public bool Hdr { get; init; }
    public decimal DimPercent { get; init; } = 33;
    public bool PalettePng { get; init; } = true;
    public bool UseGpu { get; init; }
    public bool FastEffects { get; init; } = true;
    public bool UseBuiltinFallback { get; init; } = true;

    [JsonIgnore]
    public OutputFormat OutputFormat => (Format ?? "").ToLowerInvariant() switch
    {
        "bdn" => OutputFormat.Bdn,
        "both" => OutputFormat.Both,
        _ => OutputFormat.Sup
    };
}

public sealed record CreateJobsRequest
{
    public List<string> SourcePaths { get; init; } = [];
    public string? OutputDirectory { get; init; }
    public string? FontDirectory { get; init; }
    public JobOptions Options { get; init; } = new();
    public Dictionary<string, string> FontReplacements { get; init; } = new(StringComparer.OrdinalIgnoreCase);
}

public static class JobKinds
{
    public const string Convert = "convert";
    public const string Mux = "mux";

    public static bool IsMux(JobRecord job) => string.Equals(job.Kind, Mux, StringComparison.OrdinalIgnoreCase);
    public static string Normalize(string? kind) => string.Equals(kind, Mux, StringComparison.OrdinalIgnoreCase) ? Mux : Convert;
}

public sealed record JobRecord
{
    public required string Id { get; init; }
    public int? SubmitterUid { get; set; }
    public required string SourcePath { get; init; }
    public required string OutputDirectory { get; init; }
    public string Kind { get; init; } = JobKinds.Convert;
    public string? SubtitlePath { get; init; }
    public string MuxLanguage { get; init; } = "zh-Hans";
    public bool OverwriteOriginal { get; init; }
    public long? SourceLength { get; init; }
    public long? SourceModifiedUtcTicks { get; init; }
    public string? FontDirectory { get; init; }
    public JobOptions Options { get; init; } = new();
    public Dictionary<string, string> FontReplacements { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public string Status { get; set; } = "queued";
    public int Progress { get; set; }
    public string? Error { get; set; }
    public List<string> Outputs { get; set; } = [];
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.Now;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.Now;
    public string LogPath => Path.Combine("logs", Id + ".log");
}

public sealed record FontUsage(string Path, int Line, string Style, bool Inline);
public sealed record FontStatus(string Name, bool Available, List<FontUsage> Usages);
public sealed record FontAnalysisResult(int FileCount, int FontCount, int MissingCount, List<FontStatus> Fonts, List<string> AvailableFonts, List<string> Errors);

public sealed record ApiError(string Code, string Message, string? Field = null);
