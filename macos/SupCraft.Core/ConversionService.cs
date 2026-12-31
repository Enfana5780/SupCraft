using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using SkiaSharp;

namespace SupCraft.Core;

public enum OutputFormat { Sup, Bdn, Both }
public sealed record ConversionOptions(
    string OutputDirectory,
    string? FontDirectory,
    int Height = 1080,
    double FrameRate = 23.976,
    OutputFormat Format = OutputFormat.Sup,
    string Language = "zho",
    bool Hdr = false,
    decimal DimPercent = 33,
    bool PalettePng = true,
    bool UseGpu = false,
    string? TempDirectory = null,
    bool KeepWorkOnFailure = true,
    string[]? ExtraFontDirectories = null,
    IReadOnlyDictionary<string, string>? RendererEnvironment = null,
    bool FastEffects = true);
public sealed record Toolchain(string Renderer, string Encoder, string Quantizer)
{
    public static Toolchain Load(string path)
    {
        var value = JsonSerializer.Deserialize<Toolchain>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? throw new ConversionException("环境", "转换组件清单无效。");
        string root = Path.GetDirectoryName(Path.GetFullPath(path))!;
        string Resolve(string name) => Path.GetFullPath(Path.Combine(root, name));
        return new(Resolve(value.Renderer), Resolve(value.Encoder), Resolve(value.Quantizer));
    }
    public static string BundledManifest => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../Resources/tools/toolchain.json"));
}

public sealed class ConversionService(Toolchain tools, IToolRunner? runner = null)
{
    readonly IToolRunner runner = runner ?? new ToolRunner();
    const int MaxBaseBytes = 244;
    const string InternalBaseName = "subtitle";
    static readonly StringComparison NameComparison =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    public static string SafeName(string name) => SafeName(name, MaxBaseBytes);
    static string SafeName(string name, int maxBytes)
    {
        // Keep all legal characters verbatim, including repeated spaces, brackets and punctuation.
        string value = name ?? "";
        try { value = value.Normalize(NormalizationForm.FormC); } catch (ArgumentException) { }
        var builder = new StringBuilder(value.Length);
        bool hasLegal = false;
        for (int i = 0; i < value.Length; i++)
        {
            char character = value[i];
            if (char.IsHighSurrogate(character) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
            {
                builder.Append(character).Append(value[++i]); hasLegal = true; continue;
            }
            if (char.IsSurrogate(character) || IsInvalidNameChar(character)) { builder.Append('_'); continue; }
            builder.Append(character);
            if (!char.IsWhiteSpace(character)) hasLegal = true;
        }
        string safe = TruncateUtf8(builder.ToString(), maxBytes);
        if (!hasLegal || safe.Length == 0 || string.IsNullOrWhiteSpace(safe) || safe is "." or "..") return "subtitle";
        return safe;
    }
    static bool IsInvalidNameChar(char value) =>
        char.IsControl(value) || value == '/' ||
        (OperatingSystem.IsWindows() && value is '\\' or ':' or '<' or '>' or '"' or '|' or '?' or '*');
    static string TruncateUtf8(string value, int maxBytes)
    {
        if (maxBytes <= 0) return "";
        if (Encoding.UTF8.GetByteCount(value) <= maxBytes) return value;
        var builder = new StringBuilder(value.Length);
        int used = 0;
        for (int i = 0; i < value.Length; i++)
        {
            char current = value[i];
            int bytes;
            if (char.IsHighSurrogate(current) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
            {
                bytes = 4;
                if (used + bytes > maxBytes) break;
                builder.Append(current).Append(value[++i]);
            }
            else if (char.IsSurrogate(current))
            {
                continue;
            }
            else
            {
                bytes = current < 0x80 ? 1 : current < 0x800 ? 2 : 3;
                if (used + bytes > maxBytes) break;
                builder.Append(current);
            }
            used += bytes;
        }
        return builder.ToString();
    }
    static string AppendSuffix(string stem, int suffix, int maxBytes)
    {
        string tag = "_" + suffix.ToString(CultureInfo.InvariantCulture);
        int maxStem = Math.Max(0, maxBytes - Encoding.UTF8.GetByteCount(tag));
        string head = TruncateUtf8(stem, maxStem);
        if (head.Length == 0) head = TruncateUtf8("subtitle", maxStem);
        return head.Length == 0 ? TruncateUtf8(tag, maxBytes) : head + tag;
    }
    public static string SafeLanguage(string name)
    {
        string safe = Regex.Replace(name ?? "", "[^A-Za-z0-9_-]+", "_").Trim('_');
        return safe.Length == 0 ? "und" : safe;
    }
    public static string UniqueName(string input, string directory, HashSet<string> used)
    {
        string stem = SafeName(Path.GetFileNameWithoutExtension(input)), name = stem;
        for (int i = 2; ExistsName(directory, name, used); i++) name = AppendSuffix(stem, i, MaxBaseBytes);
        used.Add(Path.GetFullPath(Path.Combine(directory, name))); return name;
    }
    static bool ExistsName(string directory, string candidate, HashSet<string> used)
    {
        if (used.Contains(Path.GetFullPath(Path.Combine(directory, candidate)))) return true;
        if (File.Exists(Path.Combine(directory, candidate + ".sup"))
            || File.Exists(Path.Combine(directory, candidate + ".xml"))) return true;
        if (!Directory.Exists(directory)) return false;
        string prefix = candidate + "_";
        foreach (string entry in Directory.EnumerateFiles(directory))
        {
            string fileName = Path.GetFileName(entry);
            if (fileName.StartsWith(prefix, NameComparison) && fileName.EndsWith(".png", NameComparison)) return true;
        }
        return false;
    }
    public static string ResolveOutputDirectory(string input, string? directory) =>
        string.IsNullOrWhiteSpace(directory) ? Path.GetDirectoryName(Path.GetFullPath(input))! : Path.GetFullPath(directory.Trim());

    public static string Config(string quantizer, bool useGpu = false) => $"[PILIQ]\nquality=95\nspeed=4\ndither=95\nquantizer={quantizer}\n\n[SUPer]\nuse_gpu={(useGpu ? 1 : 0)}\nlayout_mode=2\nabort_on_error=0\n";

    public async Task<IReadOnlyList<string>> ConvertAsync(string input, ConversionOptions options, HashSet<string> used, Action<string> log, CancellationToken token)
    {
        if (options.Height is not (720 or 1080 or 1440 or 2160)) throw new ConversionException("参数", "分辨率无效。");
        if (!new[] { 23.976, 24, 25, 29.97, 50, 59.94 }.Contains(options.FrameRate) || options.DimPercent is < 0 or > 100)
            throw new ConversionException("参数", "帧率或亮度缩减值无效。");
        if (options.Height > 1080 && options.Format != OutputFormat.Bdn) throw new ConversionException("参数", "1440p / 2160p 仅支持 BDN。");
        if (!File.Exists(tools.Renderer) || options.Format != OutputFormat.Bdn && (!File.Exists(tools.Encoder) || !File.Exists(tools.Quantizer)))
            throw new ConversionException("环境", "转换组件不完整，请使用完整应用包。");
        var document = AssDocument.Read(input);
        var fonts = FontCatalog.ReadDirectory(options.FontDirectory);
        var extraFonts = (options.ExtraFontDirectories ?? [])
            .SelectMany(directory => FontCatalog.ReadDirectory(directory, false))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (!string.IsNullOrWhiteSpace(options.FontDirectory) && fonts.Length == 0) throw new ConversionException("字体目录", "所选目录没有 TTF、OTF 或 TTC 字体。");
        var catalog = FontCatalog.Create(options.FontDirectory, options.ExtraFontDirectories);
        var missing = document.Fonts.Where(f => !catalog.Available(f)).ToArray();
        if (missing.Length > 0) log("[警告] 缺失字体：" + string.Join("、", missing) + "；替代字体可能改变排版。");
        if (document.SkippedLines.Count > 0) log($"跳过 {document.SkippedLines.Count} 条空字幕；原始行号：{string.Join('、', document.SkippedLines.Take(20))}。原 ASS 不变。");
        options = options with { OutputDirectory = ResolveOutputDirectory(input, options.OutputDirectory) };
        Directory.CreateDirectory(options.OutputDirectory);
        string name = UniqueName(input, options.OutputDirectory, used);
        string workRoot = string.IsNullOrWhiteSpace(options.TempDirectory)
            ? Path.Combine(Path.GetTempPath(), "SupCraft")
            : Path.GetFullPath(options.TempDirectory);
        string work = Path.Combine(workRoot, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work); bool completed = false;
        log($"开始：{Path.GetFileName(input)}；{document.EventCount} 条事件；临时目录：{work}");
        try
        {
            string ass = Path.Combine(work, "input.ass"), xml = Path.Combine(work, "bdn.xml");
            int guards = document.WriteConversionCopy(ass);
            if (guards > 0) log($"淡入采样：保护 {guards} 个起点，仅修改临时副本。");
            var args = new List<string> { "-v", options.Height == 720 ? "720p" : "1080p", "-f", options.FrameRate.ToString(CultureInfo.InvariantCulture), "--floor-ms", "-t", InternalBaseName, "-l", SafeLanguage(options.Language) };
            var stagedFonts = fonts.Concat(extraFonts).Distinct(StringComparer.Ordinal).ToArray();
            if (stagedFonts.Length > 0)
            {
                string directory = Path.Combine(work, "fonts"); Directory.CreateDirectory(directory);
                for (int i = 0; i < stagedFonts.Length; i++) { token.ThrowIfCancellationRequested(); File.Copy(stagedFonts[i], Path.Combine(directory, $"{i:D5}" + Path.GetExtension(stagedFonts[i]))); }
                args.AddRange(["--fontdir", directory]);
            }
            if (options.Hdr) args.AddRange(["--dim", options.DimPercent.ToString(CultureInfo.InvariantCulture)]);
            if (options.Format == OutputFormat.Bdn && options.Height <= 1080 && options.PalettePng) args.AddRange(["-q", "255", "-r"]);
            args.Add(ass);
            await runner.RunAsync(tools.Renderer, args, work, options.RendererEnvironment, log, token);
            ValidateBdn(xml);
            if (BdnEnd(xml, options.FrameRate) + 0.5 < document.LastEnd)
            {
                log("[警告] BDN 尾部不足；仅从临时副本尾部移除 \\fad 后重试。");
                document.WriteConversionCopy(ass, removeTailFade: true);
                await runner.RunAsync(tools.Renderer, args, work, options.RendererEnvironment, log, token);
                ValidateBdn(xml);
                if (BdnEnd(xml, options.FrameRate) + 0.5 < document.LastEnd) throw new ConversionException("BDN 验证", "重试后仍缺少末尾字幕。", work);
            }
            if (options.Height > 1080) ScaleBdn(xml, options.Height);
            var outputs = new List<string>();
            if (options.Format != OutputFormat.Bdn)
            {
                string sup = Path.Combine(work, "frames.sup");
                bool encoded = false;
                if (options.FastEffects && !options.Hdr && !options.UseGpu && IsDense(xml, options))
                {
                    log("逐帧加速：SDR BT.709，保留密集特效帧，适合软件播放。");
                    try
                    {
                        await EncodeFramesAsync(xml, sup, work, log, token);
                        ValidateSup(sup, document.LastEnd);
                        encoded = true;
                    }
                    catch (ConversionException ex)
                    {
                        token.ThrowIfCancellationRequested();
                        log($"[警告] 逐帧加速失败，改用 SUPer。{ex.Details}");
                    }
                }
                if (!encoded)
                {
                    sup = Path.Combine(work, "output.sup");
                    string config = Path.Combine(work, "super.ini");
                    File.WriteAllText(config, Config(tools.Quantizer, options.UseGpu));
                    var env = new Dictionary<string, string> { ["SUPCRAFT_JOB_CONFIG"] = config, ["PYTHONUNBUFFERED"] = "1" };
                    log(options.UseGpu ? "SUPer：请求 OpenCL 加速；设备不可用时由编码器回退 CPU。" : "SUPer：使用 CPU 编码。");
                    await runner.RunAsync(tools.Encoder, ["-i", xml, "-b", options.Hdr ? "2020" : "709", "-q", "3", "-t", "4", "-y", sup], work, env, log, token);
                    ValidateSup(sup, document.LastEnd);
                }
                token.ThrowIfCancellationRequested();
                string target = Path.Combine(options.OutputDirectory, name + ".sup"); File.Copy(sup, target, overwrite: false); outputs.Add(target);
            }
            if (options.Format != OutputFormat.Sup)
            {
                token.ThrowIfCancellationRequested();
                var bdn = XDocument.Load(xml);
                // Publish each image with a task prefix; never overwrite another task's PNGs.
                int i = 0;
                var renamed = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var graphic in bdn.Descendants("Graphic"))
                {
                    string relative = graphic.Value;
                    if (!renamed.TryGetValue(relative, out string? targetName))
                    {
                        string desiredStem = name + "_" + (i++).ToString("D6", CultureInfo.InvariantCulture); targetName = desiredStem + ".png";
                        for (int suffix = 2; File.Exists(Path.Combine(options.OutputDirectory, targetName)); suffix++)
                        {
                            string tag = "_" + suffix.ToString(CultureInfo.InvariantCulture);
                            int maxStem = 251 - Encoding.UTF8.GetByteCount(tag);
                            string head = TruncateUtf8(desiredStem, Math.Max(0, maxStem));
                            if (head.Length == 0) head = TruncateUtf8("subtitle", Math.Max(0, maxStem));
                            targetName = head + tag + ".png";
                        }
                        File.Copy(AssetPath(work, relative), Path.Combine(options.OutputDirectory, targetName), overwrite: false); renamed.Add(relative, targetName);
                    }
                    graphic.Value = targetName;
                }
                string target = Path.Combine(options.OutputDirectory, name + ".xml");
                using (var stream = new FileStream(target, FileMode.CreateNew)) bdn.Save(stream);
                ValidateBdn(target); outputs.Add(target);
            }
            log("完成：" + string.Join("；", outputs)); completed = true; return outputs;
        }
        finally
        {
            if (completed || !options.KeepWorkOnFailure)
            {
                try { Directory.Delete(work, true); }
                catch (IOException ex) { log("临时目录清理失败：" + ex.Message); }
            }
            else log("失败或取消任务的临时目录已保留：" + work);
        }
    }

    async Task EncodeFramesAsync(string xml, string sup, string work, Action<string> log, CancellationToken token)
    {
        string exe = Environment.ProcessPath ?? throw new ConversionException("逐帧加速", "无法定位程序。");
        var args = new List<string>();
        if (Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            args.Add(Path.GetFullPath(Environment.GetCommandLineArgs()[0]));
        args.AddRange([FramePgs.Command, Path.GetFullPath(tools.Quantizer), Path.GetFullPath(xml), Path.GetFullPath(sup)]);
        var env = new Dictionary<string, string>
        {
            ["OMP_NUM_THREADS"] = "1", ["RAYON_NUM_THREADS"] = "1", ["TRIM_API_TOKEN"] = ""
        };
        await runner.RunAsync(exe, args, work, env, log, token);
    }

    // Only switch encoders for a sustained run of 24 adjacent one/two-frame cues.
    static bool IsDense(string path, ConversionOptions options)
    {
        var bdn = XDocument.Load(path);
        var format = bdn.Root?.Element("Description")?.Element("Format");
        if ((string?)format?.Attribute("VideoFormat") != options.Height + "p" ||
            !double.TryParse((string?)format?.Attribute("FrameRate"), NumberStyles.Float, CultureInfo.InvariantCulture, out double rate) ||
            rate != options.FrameRate || !string.Equals((string?)format?.Attribute("DropFrame"), "False", StringComparison.OrdinalIgnoreCase)) return false;
        var events = bdn.Root?.Element("Events")?.Elements("Event").ToArray();
        if (events == null || events.Length is < 48 or > 30000) return false;
        int fps = (int)Math.Round(rate);
        long Index(XAttribute? tc)
        {
            var parts = tc?.Value.Split(':');
            if (parts?.Length != 4 || !int.TryParse(parts[0], out int h) || !int.TryParse(parts[1], out int m) ||
                !int.TryParse(parts[2], out int s) || !int.TryParse(parts[3], out int f) ||
                h < 0 || m is < 0 or >= 60 || s is < 0 or >= 60 || f < 0 || f >= fps) return -1;
            return ((h * 60L + m) * 60 + s) * fps + f;
        }
        long last = -1;
        int run = 0;
        bool dense = false;
        foreach (var e in events)
        {
            long start = Index(e.Attribute("InTC")), end = Index(e.Attribute("OutTC"));
            if (start < 0 || start < last || end <= start || e.Elements("Graphic").Count() != 1) return false;
            if (start != last || end - start > 2) run = 0;
            if (end - start <= 2 && ++run >= 24) dense = true;
            last = end;
        }
        return dense;
    }

    public static string AssetPath(string directory, string name)
    {
        if (string.IsNullOrEmpty(name) || Path.IsPathRooted(name)) throw new ConversionException("BDN 验证", "图像引用超出任务目录。", name);
        string root = Path.GetFullPath(directory);
        if (!root.EndsWith(Path.DirectorySeparatorChar)) root += Path.DirectorySeparatorChar;
        string path = Path.GetFullPath(Path.Combine(directory, name));
        StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!path.StartsWith(root, comparison)) throw new ConversionException("BDN 验证", "图像引用超出任务目录。", name);
        return path;
    }
    public static void ValidateBdn(string path)
    {
        if (!File.Exists(path)) throw new ConversionException("BDN 验证", "未生成 BDN XML。", path);
        try
        {
            var graphics = XDocument.Load(path).Descendants("Graphic").ToArray();
            if (graphics.Length == 0) throw new ConversionException("BDN 验证", "BDN 没有图像事件。");
            foreach (var graphic in graphics) if (!File.Exists(AssetPath(Path.GetDirectoryName(path)!, graphic.Value))) throw new ConversionException("BDN 验证", "BDN 引用的 PNG 不存在。", graphic.Value);
        }
        catch (System.Xml.XmlException ex) { throw new ConversionException("BDN 验证", "XML 结构无效。", ex.Message); }
    }
    public static double BdnEnd(string path, double rate)
    {
        int nominal = (int)Math.Round(rate); double end = 0;
        foreach (var entry in XDocument.Load(path).Descendants("Event"))
        {
            var parts = ((string?)entry.Attribute("OutTC") ?? "").Split(':');
            if (parts.Length != 4 || parts.Any(p => !int.TryParse(p, out _))) throw new ConversionException("BDN 验证", "BDN 结束时间无效。");
            var values = parts.Select(int.Parse).ToArray();
            end = Math.Max(end, ((values[0] * 3600 + values[1] * 60 + values[2]) * nominal + values[3]) / rate);
        }
        return end;
    }
    public static void ValidateSup(string path, double expectedEnd)
    {
        if (!File.Exists(path)) throw new ConversionException("SUP 验证", "未生成 SUP。", path);
        using var stream = File.OpenRead(path); Span<byte> header = stackalloc byte[13]; uint last = 0; int segments = 0;
        while (stream.Position < stream.Length)
        {
            if (stream.Read(header) != 13 || header[0] != 'P' || header[1] != 'G') throw new ConversionException("SUP 验证", "SUP 段标记或文件边界损坏。");
            last = Math.Max(last, BinaryPrimitives.ReadUInt32BigEndian(header[2..6]));
            int length = BinaryPrimitives.ReadUInt16BigEndian(header[11..13]);
            if (stream.Position + length > stream.Length) throw new ConversionException("SUP 验证", "SUP 段数据不完整。");
            stream.Position += length; segments++;
        }
        if (segments == 0 || last / 90000.0 + 1 < expectedEnd) throw new ConversionException("SUP 验证", "SUP 为空或尾部时间不足。");
    }
    public static void ScaleBdn(string path, int height)
    {
        var document = XDocument.Load(path); var format = document.Descendants("Format").FirstOrDefault() ?? throw new ConversionException("BDN 验证", "BDN 缺少 Format。");
        double scale = height / 1080.0; format.SetAttributeValue("VideoFormat", height + "p");
        var scaled = new HashSet<string>(StringComparer.Ordinal);
        foreach (var graphic in document.Descendants("Graphic"))
        {
            string file = AssetPath(Path.GetDirectoryName(path)!, graphic.Value);
            int width = (int)Math.Round(int.Parse(graphic.Attribute("Width")!.Value) * scale), h = (int)Math.Round(int.Parse(graphic.Attribute("Height")!.Value) * scale);
            if (scaled.Add(file))
            {
                using var original = SKBitmap.Decode(file) ?? throw new ConversionException("图像", "无法读取 PNG。", file);
                using var surface = SKSurface.Create(new SKImageInfo(width, h, SKColorType.Bgra8888, SKAlphaType.Premul));
                using var image = SKImage.FromBitmap(original);
                surface.Canvas.Clear(SKColors.Transparent);
                surface.Canvas.DrawImage(image, new SKRect(0, 0, width, h), new SKSamplingOptions(SKFilterMode.Linear));
                using var output = surface.Snapshot(); using var data = output.Encode(SKEncodedImageFormat.Png, 100);
                File.WriteAllBytes(file, data.ToArray());
            }
            graphic.SetAttributeValue("Width", width); graphic.SetAttributeValue("Height", h);
            foreach (string coordinate in new[] { "X", "Y" }) graphic.SetAttributeValue(coordinate, (int)Math.Round(int.Parse(graphic.Attribute(coordinate)!.Value) * scale));
        }
        document.Save(path);
    }
}
