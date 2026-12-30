using System.Globalization;
using System.Text;
using System.Xml.Linq;
using SupCraft.Core;

namespace SupCraft.Server;

public static class OutputPublisher
{
    const int MaxBaseBytes = 251;
    const int MaxBdnBaseBytes = 244;
    const UnixFileMode PrivateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    public sealed class JobTempDirectory
    {
        readonly string root;
        public string Root => root;
        public string Path { get; }

        internal JobTempDirectory(string root, string path)
        {
            this.root = root;
            Path = path;
        }

        public void Delete(Action<string> log)
        {
            try
            {
                if (IsSymbolicLink(Path)) TryUnlink(Path);
                else if (Directory.Exists(Path)) DeleteTreeNoFollow(Path);
                else if (File.Exists(Path)) File.Delete(Path);
            }
            catch (Exception ex)
            {
                SafeLog(log, "任务临时目录清理失败：" + ex.Message);
            }
            try
            {
                if (!IsSymbolicLink(root) && Directory.Exists(root)) Directory.Delete(root, recursive: false);
            }
            catch (Exception)
            {
                // Other jobs may still be using the shared temp root.
            }
        }
    }

    public static JobTempDirectory CreateTemp(string outputDirectory)
    {
        Directory.CreateDirectory(outputDirectory);
        string root = System.IO.Path.Combine(outputDirectory, ".supcraft-tmp");
        if (IsSymbolicLink(root) || File.Exists(root))
            throw new ApiException("temp_invalid", "临时目录位置无效或为符号链接：" + root);
        if (!Directory.Exists(root)) CreatePrivateDirectory(root);
        if (IsSymbolicLink(root) || !Directory.Exists(root))
            throw new ApiException("temp_invalid", "临时目录位置无效或为符号链接：" + root);

        for (int attempt = 0; attempt < 16; attempt++)
        {
            string path = System.IO.Path.Combine(root, "task-" + Guid.NewGuid().ToString("N"));
            if (File.Exists(path) || Directory.Exists(path) || IsSymbolicLink(path)) continue;
            try
            {
                CreatePrivateDirectory(path);
            }
            catch (IOException)
            {
                if (IsSymbolicLink(path)) throw new ApiException("temp_invalid", "任务临时目录不能是符号链接。");
                continue;
            }
            if (IsSymbolicLink(path))
                throw new ApiException("temp_invalid", "任务临时目录不能是符号链接。");
            return new JobTempDirectory(root, path);
        }
        throw new ApiException("temp_create_failed", "无法创建任务临时目录。");
    }

    static void CreatePrivateDirectory(string path)
    {
        if (OperatingSystem.IsWindows()) Directory.CreateDirectory(path);
        else Directory.CreateDirectory(path, PrivateMode);
    }

    public static bool IsSymbolicLink(string path)
    {
        try
        {
            var file = new FileInfo(path);
            if (file.LinkTarget != null) return true;
            if (file.Exists && (file.Attributes & FileAttributes.ReparsePoint) != 0) return true;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        try
        {
            var directory = new DirectoryInfo(path);
            if (directory.LinkTarget != null) return true;
            if (directory.Exists && (directory.Attributes & FileAttributes.ReparsePoint) != 0) return true;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return false;
    }

    static void DeleteTreeNoFollow(string path)
    {
        if (IsSymbolicLink(path))
        {
            TryUnlink(path);
            return;
        }
        if (Directory.Exists(path))
        {
            foreach (string entry in Directory.EnumerateFileSystemEntries(path)) DeleteTreeNoFollow(entry);
            Directory.Delete(path, recursive: false);
        }
        else if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    static void TryUnlink(string path)
    {
        try { File.Delete(path); }
        catch (Exception)
        {
            try { Directory.Delete(path, recursive: false); }
            catch (Exception) { }
        }
    }

    public static string SafeBaseName(string sourcePath) =>
        SanitizeStem(System.IO.Path.GetFileNameWithoutExtension(sourcePath), MaxBaseBytes);

    static string SanitizeStem(string? name, int maxBytes)
    {
        // fnOS runs on Linux: keep the original filename stem verbatim, including trailing dots,
        // punctuation and emoji. Only control characters and path separators are removed.
        var builder = new StringBuilder((name ?? "").Length);
        foreach (var rune in (name ?? "").EnumerateRunes())
        {
            if (Rune.IsControl(rune)) continue;
            if (rune.Value is '/' or '\\') continue;
            builder.Append(rune.ToString());
        }
        string safe = TruncateUtf8(builder.ToString(), maxBytes);
        return safe.Length == 0 ? "subtitle" : safe;
    }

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

    public static string ChooseUniqueBase(string outputDirectory, string desiredBase, int maxBaseBytes = MaxBaseBytes)
    {
        string desired = SanitizeStem(desiredBase, maxBaseBytes);
        for (int suffix = 1; ; suffix++)
        {
            string candidate;
            if (suffix == 1)
            {
                candidate = desired;
            }
            else
            {
                string tag = "_" + suffix.ToString(CultureInfo.InvariantCulture);
                int maxStem = maxBaseBytes - Encoding.UTF8.GetByteCount(tag);
                string stem = TruncateUtf8(desired, Math.Max(0, maxStem));
                if (stem.Length == 0) stem = TruncateUtf8("subtitle", Math.Max(0, maxStem));
                candidate = stem + tag;
            }
            if (!BaseExists(outputDirectory, candidate)) return candidate;
        }
    }

    static bool BaseExists(string outputDirectory, string baseName)
    {
        string supName = baseName + ".sup";
        string xmlName = baseName + ".xml";
        string pngPrefix = baseName + "_";
        try
        {
            foreach (string entry in Directory.EnumerateFileSystemEntries(outputDirectory))
            {
                string name = System.IO.Path.GetFileName(entry);
                if (string.Equals(name, supName, AppPaths.PathComparison)) return true;
                if (string.Equals(name, xmlName, AppPaths.PathComparison)) return true;
                if (name.StartsWith(pngPrefix, AppPaths.PathComparison)
                    && name.EndsWith(".png", AppPaths.PathComparison)) return true;
            }
            return false;
        }
        catch (DirectoryNotFoundException)
        {
            return false;
        }
    }

    public static IReadOnlyList<string> Publish(
        string stageDirectory,
        string? stagedSup,
        string? stagedXml,
        string outputDirectory,
        string desiredBase,
        double expectedEnd,
        Action<string> log,
        CancellationToken cancellationToken)
    {
        if (stagedSup == null && stagedXml == null)
            throw new ConversionException("发布", "没有可发布的转换输出。");
        if (stagedSup != null)
        {
            if (!File.Exists(stagedSup)) throw new ConversionException("SUP 验证", "未生成 SUP。", stagedSup);
            ConversionService.ValidateSup(stagedSup, expectedEnd);
        }
        if (stagedXml != null)
        {
            if (!File.Exists(stagedXml)) throw new ConversionException("BDN 验证", "未生成 BDN XML。", stagedXml);
            ConversionService.ValidateBdn(stagedXml);
        }
        cancellationToken.ThrowIfCancellationRequested();
        // SUP alone may use the full 251-byte stem; BDN reserves 11 bytes for "_000000.png".
        int maxBaseBytes = stagedXml != null ? MaxBdnBaseBytes : MaxBaseBytes;
        string finalBase = ChooseUniqueBase(outputDirectory, desiredBase, maxBaseBytes);
        var moves = new List<(string Source, string Destination)>();
        var outputs = new List<string>();
        string? supTarget = null;
        string? xmlTarget = null;

        if (stagedSup != null)
        {
            supTarget = System.IO.Path.Combine(outputDirectory, finalBase + ".sup");
            moves.Add((stagedSup, supTarget));
        }
        if (stagedXml != null)
        {
            string xmlPath = System.IO.Path.GetFullPath(stagedXml);
            string xmlDirectory = System.IO.Path.GetDirectoryName(xmlPath)!;
            var document = XDocument.Load(xmlPath);
            var graphics = document.Descendants("Graphic").ToArray();
            if (graphics.Length == 0) throw new ConversionException("BDN 验证", "BDN 没有图像事件。");

            var assets = new Dictionary<string, string>(AppPaths.PathComparer);
            int index = 0;
            foreach (var graphic in graphics)
            {
                string relative = graphic.Value.Trim();
                string source = System.IO.Path.GetFullPath(ConversionService.AssetPath(xmlDirectory, relative));
                if (!assets.TryGetValue(source, out string? finalName))
                {
                    if (IsSymbolicLink(source)) throw new ConversionException("BDN 验证", "PNG 不能是符号链接。", relative);
                    if (!File.Exists(source)) throw new ConversionException("BDN 验证", "BDN 引用的 PNG 不存在。", relative);
                    finalName = $"{finalBase}_{index++:D6}.png";
                    assets.Add(source, finalName);
                    moves.Add((source, System.IO.Path.Combine(outputDirectory, finalName)));
                }
                graphic.Value = finalName;
            }
            document.Save(xmlPath);
            xmlTarget = System.IO.Path.Combine(outputDirectory, finalBase + ".xml");
            moves.Add((xmlPath, xmlTarget));
        }

        var published = new List<string>();
        try
        {
            foreach (var (source, destination) in moves)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (File.Exists(destination) || Directory.Exists(destination))
                    throw new IOException("目标文件已存在：" + destination);
                File.Move(source, destination, overwrite: false);
                published.Add(destination);
            }
            cancellationToken.ThrowIfCancellationRequested();
        }
        catch (Exception)
        {
            foreach (string destination in published.AsEnumerable().Reverse())
            {
                try
                {
                    if (File.Exists(destination)) File.Delete(destination);
                }
                catch (Exception ex)
                {
                    SafeLog(log, "撤回已发布文件失败：" + destination + "：" + ex.Message);
                }
            }
            throw;
        }

        if (supTarget != null) outputs.Add(supTarget);
        if (xmlTarget != null) outputs.Add(xmlTarget);
        return outputs;
    }

    static void SafeLog(Action<string> log, string message)
    {
        try { log(message); }
        catch (Exception) { }
    }
}
