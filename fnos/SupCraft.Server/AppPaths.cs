namespace SupCraft.Server;

public sealed class AppPaths
{
    public string AppDirectory { get; }
    public string DataDirectory { get; }
    public string WebRoot { get; }
    public string BuiltinFontDirectory { get; }
    public string ToolchainPath { get; }
    public string LogDirectory { get; }
    public string SocketPath { get; }
    public bool IsDevelopment { get; }
    public string[] DevRoots { get; }

    public AppPaths()
    {
        string env(string name) => Environment.GetEnvironmentVariable(name) ?? "";
        string first(params string[] values) => values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value)) ?? "";

        AppDirectory = Path.GetFullPath(first(env("TRIM_APPDEST"), env("SUPCRAFT_APP_DIR"), AppContext.BaseDirectory));
        DataDirectory = Path.GetFullPath(first(env("TRIM_PKGVAR"), env("SUPCRAFT_DATA_DIR"), Path.Combine(AppDirectory, "data")));
        WebRoot = Path.GetFullPath(first(env("SUPCRAFT_WEB_ROOT"), FindWebRoot(AppDirectory)));
        BuiltinFontDirectory = Path.GetFullPath(first(env("SUPCRAFT_BUILTIN_FONTS"), Path.Combine(AppDirectory, "fonts")));
        ToolchainPath = Path.GetFullPath(first(env("SUPCRAFT_TOOLCHAIN"), Path.Combine(AppDirectory, "tools", "toolchain.json")));
        LogDirectory = Path.Combine(DataDirectory, "logs");
        SocketPath = Path.GetFullPath(first(env("SUPCRAFT_SOCKET"), Path.Combine(AppDirectory, "app.sock")));
        string devFlag = env("SUPCRAFT_DEV").Trim().ToLowerInvariant();
        bool development = devFlag is "1" or "true";
        if (development && Environment.GetEnvironmentVariable("TRIM_APPDEST") is not null)
            throw new InvalidOperationException("SUPCRAFT_DEV cannot be used together with TRIM_APPDEST.");
        IsDevelopment = development;
        string configuredRoots = IsDevelopment ? env("SUPCRAFT_DEV_ROOTS") : "";
        DevRoots = configuredRoots
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(value => Path.IsPathFullyQualified(value) ? Path.TrimEndingDirectorySeparator(Path.GetFullPath(value)) : value)
            .Distinct(PathComparer)
            .ToArray();

        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(LogDirectory);
    }

    public static StringComparer PathComparer => OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    public static StringComparison PathComparison => OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    static string FindWebRoot(string appDirectory)
    {
        foreach (string candidate in new[]
        {
            Path.Combine(appDirectory, "wwwroot"),
            Path.Combine(appDirectory, "www"),
            Path.Combine(appDirectory, "..", "..", "..", "web"),
            Path.Combine(appDirectory, "..", "..", "..", "..", "web")
        })
        {
            string full = Path.GetFullPath(candidate);
            if (File.Exists(Path.Combine(full, "index.html"))) return full;
        }
        return Path.Combine(appDirectory, "wwwroot");
    }
}
