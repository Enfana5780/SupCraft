using System.Buffers.Binary;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using SkiaSharp;
using SupCraft.Core;

static class Program
{
    static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    static void Reject(Action action) { try { action(); } catch (ConversionException) { return; } throw new Exception("Invalid input was accepted"); }
    const string Script = "[Script Info]\n[V4+ Styles]\nFormat: Name, Fontname\nStyle: Default,Arial\n[Events]\nFormat: Layer, Start, End, Style, Text\nDialogue: 0,0:00:00.00,0:00:00.00,Default,  \nDialogue: 0,0:00:00.50,0:00:03.20,Default,{\\fad(50,50)}字幕 WMWM\n";
    static async Task<int> Main(string[] args)
    {
        if (args is [FramePgs.Command, ..]) return FramePgs.RunWorker(args);
        if (args.Length > 0 && args[0] == "--child-wait") { File.WriteAllText(args[1], Environment.ProcessId.ToString()); await Task.Delay(Timeout.Infinite); return 0; }
        if (args.Length > 0 && args[0] == "--child-echo") { File.WriteAllText(args[1], args[2] + "\n" + Environment.GetEnvironmentVariable("SUPCRAFT_TEST_VALUE")); return 0; }
        string root = Path.Combine(Path.GetTempPath(), "SupCraft-checks-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            if (args.Length > 0 && args[0] == "--native") await Native(Path.GetFullPath(args[1]), root);
            else if (args.Length > 0 && args[0] == "--renderer") await RenderOnly(Path.GetFullPath(args[1]), Path.GetFullPath(args[2]), root);
            else await Checks(root);
            Console.WriteLine("PASS: SupCraft checks."); return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); Console.Error.WriteLine("Kept checks at " + root); return 1; }
    }
    static async Task Checks(string root)
    {
        string source = Path.Combine(root, "字幕.ass"), clean = Path.Combine(root, "clean.ass");
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        foreach (var encoding in new Encoding[] { new UTF8Encoding(false), new UTF8Encoding(true), Encoding.GetEncoding(936) })
        {
            File.WriteAllText(source, Script, encoding); byte[] original = File.ReadAllBytes(source); var doc = AssDocument.Read(source);
            Require(doc.EventCount == 1 && doc.SkippedLines.Count == 1 && doc.LastEnd == 3.2, "Empty-row preflight/tail regression");
            Require(doc.WriteConversionCopy(clean) == 1, "Expected one fade guard");
            Require(File.ReadAllText(clean).Contains(@"0:00:00.51,0:00:00.55,Default,{\an7\pos(1,1)\alpha&HFF&}.") &&
                File.ReadAllText(clean).Contains(@"{\fad(50,50)}字幕 WMWM"), "Guard timing and original fade");
            Require(File.ReadAllText(clean).Contains("字幕") && !File.ReadAllText(clean).Contains("0:00:00.00"), "Working copy encoding/empty row");
            doc.WriteConversionCopy(clean, true); Require(!File.ReadAllText(clean).Contains("\\fad"), "Tail fade retry");
            Require(File.ReadAllBytes(source).SequenceEqual(original), "Source bytes changed");
        }
        File.WriteAllText(source, Script.Replace("0:00:03.20", "0:00:00.20")); Reject(() => AssDocument.Read(source));
        File.WriteAllText(source, Script); Require(AssDocument.Read(source).Fonts.Contains("Arial"), "Font reference parser");
        Require(ConversionService.Config("/app/quant.dylib").Contains("use_gpu=0\n"), "GPU default must match Windows CPU default");
        Require(ConversionService.Config("/app/quant.dylib", true).Contains("use_gpu=1\n"), "GPU opt-in");
        Require(ConversionService.SafeName("字幕 01") == "字幕 01", "Unicode subtitle names must be preserved");
        Require(ConversionService.SafeName("字幕【测试】 [01]  (A)！？，。") == "字幕【测试】 [01]  (A)！？，。", "Punctuation, brackets and repeated spaces must be preserved");
        bool windows = OperatingSystem.IsWindows();
        Require(ConversionService.SafeName("a/b:c") == (windows ? "a_b_c" : "a_b:c"), "Platform filename characters must match filesystem rules");
        Require(ConversionService.SafeName("a/b\\c:d\u0001e") == (windows ? "a_b_c_d_e" : "a_b\\c:d_e"), "Separators and control characters must be replaced safely");
        Require(ConversionService.SafeName("a<b>c\"d|e?f*g") == (windows ? "a_b_c_d_e_f_g" : "a<b>c\"d|e?f*g"), "Windows illegal filename characters must only be replaced on Windows");
        Require(ConversionService.SafeName(" leading  name") == " leading  name", "Leading and repeated spaces must be preserved");
        Require(ConversionService.SafeName("..") == "subtitle", "Empty safe names must fall back to subtitle");
        string longName = ConversionService.SafeName(string.Concat(Enumerable.Repeat("😀", 100)));
        Require(longName.Length > 0 && System.Text.Encoding.UTF8.GetByteCount(longName) <= 244 && !char.IsHighSurrogate(longName[^1]), "UTF-8 filename length must be bounded without splitting characters");
        Require(ConversionService.SafeLanguage("zho") == "zho" && ConversionService.SafeLanguage("中文") == "und", "Language codes must stay ASCII");
        string pngDirectory = Path.Combine(root, "png-collision"); Directory.CreateDirectory(pngDirectory);
        File.WriteAllText(Path.Combine(pngDirectory, "clip_000000.png"), "existing");
        Require(ConversionService.UniqueName("clip.ass", pngDirectory, new HashSet<string>()) == "clip_2", "BDN PNG prefix collision must be reserved");
        string bracketDirectory = Path.Combine(root, "bracket-collision"); Directory.CreateDirectory(bracketDirectory);
        File.WriteAllText(Path.Combine(bracketDirectory, "a[b]_000000.png"), "existing");
        Require(ConversionService.UniqueName("a[b].ass", bracketDirectory, new HashSet<string>()) == "a[b]_2", "Literal BDN PNG prefix collision must be reserved");
        string literalDirectory = Path.Combine(root, "literal-collision"); Directory.CreateDirectory(literalDirectory);
        File.WriteAllText(Path.Combine(literalDirectory, "ab_000000.png"), "other");
        Require(ConversionService.UniqueName("a[b].ass", literalDirectory, new HashSet<string>()) == "a[b]", "BDN PNG collision checks must match literally instead of as wildcards");
        string longCollisionDirectory = Path.Combine(root, "long-collision"); Directory.CreateDirectory(longCollisionDirectory);
        string longStem = ConversionService.SafeName(new string('字', 300));
        File.WriteAllText(Path.Combine(longCollisionDirectory, longStem + "_000000.png"), "existing");
        string longUnique = ConversionService.UniqueName(new string('字', 300) + ".ass", longCollisionDirectory, new HashSet<string>());
        Require(longUnique.EndsWith("_2", StringComparison.Ordinal) && System.Text.Encoding.UTF8.GetByteCount(longUnique) <= 244, "Collision suffixes must respect the filename byte limit");
        FontEditingChecks(root);
        Reject(() => ConversionService.AssetPath(root, "../outside.png"));
        Reject(() => ConversionService.AssetPath(root, "/outside.png"));
        Reject(() => ConversionService.AssetPath(root, "child/../../outside.png"));
        Require(ConversionService.AssetPath(root, " leading.png") == Path.Combine(root, " leading.png"), "Leading-space asset references must be preserved");
        string leadingAsset = Path.Combine(root, " leading.png"); File.WriteAllText(leadingAsset, "png");
        string leadingXml = Path.Combine(root, "leading-graphic.xml");
        new XDocument(new XElement("BDN", new XElement("Events", new XElement("Event", new XElement("Graphic", " leading.png"))))).Save(leadingXml);
        ConversionService.ValidateBdn(leadingXml);
        File.Delete(leadingAsset); File.WriteAllText(Path.Combine(root, "leading.png"), "png");
        Reject(() => ConversionService.ValidateBdn(leadingXml));
        var runner = new FakeRunner(); var tools = new Toolchain(source, source, source); var service = new ConversionService(tools, runner);
        string output = Path.Combine(root, "输出目录"); Directory.CreateDirectory(output);
        File.WriteAllText(Path.Combine(output, "subtitle.sup"), "Existing user output");
        var options = new ConversionOptions(output, null, Format: OutputFormat.Both, UseGpu: true);
        var made = await service.ConvertAsync(source, options, new HashSet<string>(), Console.WriteLine, CancellationToken.None);
        Require(made.Count == 2 && runner.Renders == 2 && runner.ConfiguredGpu, "Both outputs, tail retry and GPU configuration");
        Require(made.Any(path => path.EndsWith("字幕.sup", StringComparison.Ordinal)), "Unicode output name missing");
        Require(File.ReadAllText(Path.Combine(output, "subtitle.sup")) == "Existing user output", "Previous output overwritten");
        int titleIndex = runner.RendererArguments.IndexOf("-t");
        Require(titleIndex >= 0 && titleIndex + 1 < runner.RendererArguments.Count && runner.RendererArguments[titleIndex + 1].Length > 0 && runner.RendererArguments[titleIndex + 1].All(value => value <= 0x7f), "Renderer must receive a safe ASCII internal title");
        Require(!runner.RendererArguments.Any(value => value.Contains("字幕", StringComparison.Ordinal)) && !runner.EncoderArguments.Any(value => value.Contains("字幕", StringComparison.Ordinal)), "Final output filename must not be passed to tools");
        ConversionService.ValidateBdn(made.Single(p => p.EndsWith(".xml")));
        ConversionService.ValidateSup(made.Single(p => p.EndsWith(".sup")), 3.2);
        string specialName = "字幕【测试】 [01]  标题！";
        string specialInput = Path.Combine(root, specialName + ".ass"); File.WriteAllText(specialInput, Script);
        string specialOutput = Path.Combine(root, "special-output");
        var specialMade = await service.ConvertAsync(specialInput, new ConversionOptions(specialOutput, null, Format: OutputFormat.Both), new HashSet<string>(), Console.WriteLine, CancellationToken.None);
        Require(specialMade.Count == 2 && specialMade.Contains(Path.Combine(specialOutput, specialName + ".sup")) && specialMade.Contains(Path.Combine(specialOutput, specialName + ".xml")), "Chinese punctuation, brackets and repeated spaces must survive in output names");
        ConversionService.ValidateBdn(specialMade.Single(p => p.EndsWith(".xml")));
        ConversionService.ValidateSup(specialMade.Single(p => p.EndsWith(".sup")), 3.2);
        string specialXml = specialMade.Single(p => p.EndsWith(".xml"));
        Require(XDocument.Load(specialXml).Descendants("Graphic").All(g => g.Value.StartsWith(specialName + "_", StringComparison.Ordinal) && File.Exists(Path.Combine(specialOutput, g.Value))), "Published BDN PNGs must match the final output name");
        string leadingName = "  前导空格 标题";
        string leadingInput = Path.Combine(root, leadingName + ".ass"); File.WriteAllText(leadingInput, Script);
        string leadingOutput = Path.Combine(root, "leading-output");
        var leadingMade = await service.ConvertAsync(leadingInput, new ConversionOptions(leadingOutput, null, Format: OutputFormat.Both), new HashSet<string>(), Console.WriteLine, CancellationToken.None);
        Require(leadingMade.Count == 2 && leadingMade.Contains(Path.Combine(leadingOutput, leadingName + ".sup")) && leadingMade.Contains(Path.Combine(leadingOutput, leadingName + ".xml")), "Leading spaces must survive in output names");
        string leadingOutputXml = leadingMade.Single(p => p.EndsWith(".xml"));
        ConversionService.ValidateBdn(leadingOutputXml);
        ConversionService.ValidateSup(leadingMade.Single(p => p.EndsWith(".sup")), 3.2);
        Require(XDocument.Load(leadingOutputXml).Descendants("Graphic").All(g => g.Value.StartsWith(leadingName + "_", StringComparison.Ordinal) && File.Exists(Path.Combine(leadingOutput, g.Value))), "Published BDN PNGs must preserve leading spaces");
        string customTemp = Path.Combine(root, "custom-temp");
        var tempOptions = options with { OutputDirectory = Path.Combine(root, "temp-output"), Format = OutputFormat.Bdn, TempDirectory = customTemp, KeepWorkOnFailure = false };
        await service.ConvertAsync(source, tempOptions, new HashSet<string>(), Console.WriteLine, CancellationToken.None);
        Require(!Directory.Exists(customTemp) || !Directory.EnumerateFileSystemEntries(customTemp).Any(), "Custom temp directory was not cleaned");
        string highDir = Path.Combine(root, "high");
        var high = await service.ConvertAsync(source, options with { OutputDirectory = highDir, Height = 2160, Format = OutputFormat.Bdn }, new HashSet<string>(), Console.WriteLine, CancellationToken.None);
        var xml = XDocument.Load(high[0]); Require(xml.Descendants("Format").Single().Attribute("VideoFormat")!.Value == "2160p", "High BDN metadata");
        var graphic = xml.Descendants("Graphic").First(); using (var image = SKBitmap.Decode(Path.Combine(highDir, graphic.Value))) Require(image.Width == 80 && image.Height == 40, "High BDN actual PNG size");
        byte[] broken = new byte[14]; broken[0] = (byte)'P'; broken[1] = (byte)'G'; broken[12] = 4;
        string badSup = Path.Combine(root, "bad.sup"); File.WriteAllBytes(badSup, broken); Reject(() => ConversionService.ValidateSup(badSup, 0));
        string firstFolder = Path.Combine(root, "source-one"), secondFolder = Path.Combine(root, "source-two");
        Directory.CreateDirectory(firstFolder); Directory.CreateDirectory(secondFolder);
        var reservations = new HashSet<string>();
        foreach (string folder in new[] { firstFolder, secondFolder })
        {
            string input = Path.Combine(folder, "same.ass"); File.WriteAllText(input, Script);
            var result = await service.ConvertAsync(input, options with { OutputDirectory = "", Format = OutputFormat.Bdn }, reservations, Console.WriteLine, CancellationToken.None);
            Require(result.Single() == Path.Combine(folder, "same.xml"), "Default source-directory output or cross-directory name reservation");
            Require(!Directory.Exists(Path.Combine(folder, "subtitle-output")), "Unexpected output subdirectory");
        }
        Require(ConversionService.ResolveOutputDirectory(source, "  ") == root, "Whitespace means source directory");
        await service.ConvertAsync(source, options with { OutputDirectory = Path.Combine(root, "cpu"), UseGpu = false }, new HashSet<string>(), Console.WriteLine, CancellationToken.None);
        Require(!runner.ConfiguredGpu, "CPU selection must reach encoder configuration");
        await CheckEncodingRoutes(root, source, tools);
        await ProcessChecks(root);
    }
    static void FontEditingChecks(string root)
    {
        const string text = "[Script Info]\r\nTitle: keep me\r\n\r\n[V4+ Styles]\r\nFormat: Name, Fontname, Fontsize, Bold\r\nStyle: Default, @Arial ,62,-1\r\n[Events]\r\nFormat: Layer, Start, End, Style, Text\r\nDialogue: 0,0:00:00.50,0:00:03.20,Default,{\\fnArial\\b1}字幕{\\t(0,300,\\fnArial)}{\\fn}plain \\fnNotATag\r\n";
        var map = new Dictionary<string, string> { [AssFontDocument.Key("Arial")] = "Helvetica" };
        int number = 0;
        foreach (var encoding in new Encoding[] { new UTF8Encoding(false, true), new UTF8Encoding(true, true), Encoding.GetEncoding(936, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback), new UnicodeEncoding(false, true, true), new UnicodeEncoding(true, true, true) })
        {
            string file = Path.Combine(root, $"font-{number++}.ass"); File.WriteAllText(file, text, encoding);
            byte[] original = File.ReadAllBytes(file); var document = AssFontDocument.Read(file);
            Require(document.References.Count == 3 && document.References[0].Line == 6 && document.References[1].Line == 9, "Font parser: style, inline, transform, line numbers, plain text");
            var replaced = document.Replace(map, out int count); Require(count == 3, "Replacement count");
            string expected = text.Replace("@Arial", "@Helvetica").Replace("\\fnArial", "\\fnHelvetica");
            Require(replaced.SequenceEqual(encoding.GetPreamble().Concat(encoding.GetBytes(expected))), "Encoding/BOM/line endings/unrelated fields changed");
            string backup = document.Save(map, out count); Require(File.ReadAllBytes(backup).SequenceEqual(original), "Original backup bytes");
            Require(File.ReadAllBytes(file).SequenceEqual(replaced), "Saved font replacement");
            var current = AssFontDocument.Read(file); string next = current.Save(new Dictionary<string, string> { ["helvetica"] = "Arial" }, out count);
            Require(next != backup && File.Exists(backup) && File.ReadAllBytes(next).SequenceEqual(replaced), "Previous backup overwritten");
            Require(AssDocument.Read(file).Fonts.Contains("Arial"), "Conversion preflight must support font-editor encodings");
        }
        string gbkFile = Path.Combine(root, "unencodable.ass"); File.WriteAllText(gbkFile, text, Encoding.GetEncoding(936)); var gbk = AssFontDocument.Read(gbkFile);
        try { gbk.Save(new Dictionary<string, string> { ["arial"] = "Font😀" }, out _); throw new Exception("Unencodable name accepted"); } catch (InvalidDataException) { }
        Require(File.ReadAllBytes(gbkFile).SequenceEqual(gbk.Original), "Unencodable replacement changed original");
        File.AppendAllText(gbkFile, "; external edit"); var external = File.ReadAllBytes(gbkFile);
        try { gbk.Save(map, out _); throw new Exception("Stale source accepted"); } catch (IOException) { }
        Require(File.ReadAllBytes(gbkFile).SequenceEqual(external), "Stale replacement overwrote external edit");
        try { gbk.Replace(new Dictionary<string, string> { ["arial"] = "invalid,font" }, out _); throw new Exception("Invalid font accepted"); } catch (ArgumentException) { }
        Console.WriteLine("PASS: font references, batch replacements, encodings, backups, concurrent edit protection.");
    }
    static (string Executable, List<string> Prefix) Self()
    {
        string executable = Environment.ProcessPath!;
        return (executable, Path.GetFileNameWithoutExtension(executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase) ? [typeof(Program).Assembly.Location] : []);
    }
    static async Task ProcessChecks(string root)
    {
        var self = Self(); var runner = new ToolRunner(); string echo = Path.Combine(root, "argument echo.txt");
        string literal = "space 中文 ; $(must-not-run) ' \"";
        await runner.RunAsync(self.Executable, self.Prefix.Concat(["--child-echo", echo, literal]).ToArray(), root, new Dictionary<string, string> { ["SUPCRAFT_TEST_VALUE"] = "per-job value" }, Console.WriteLine, CancellationToken.None);
        Require(File.ReadAllText(echo) == literal + "\nper-job value", "ArgumentList/environment isolation");
        using var cancel = new CancellationTokenSource(); string pidFile = Path.Combine(root, "pid.txt");
        var waiting = runner.RunAsync(self.Executable, self.Prefix.Concat(["--child-wait", pidFile]).ToArray(), root, null, Console.WriteLine, cancel.Token);
        for (int i = 0; i < 100 && !File.Exists(pidFile); i++) await Task.Delay(50);
        Require(File.Exists(pidFile), "Cancellation helper did not start"); int pid = int.Parse(File.ReadAllText(pidFile)); cancel.Cancel();
        try { await waiting.WaitAsync(TimeSpan.FromSeconds(15)); throw new Exception("Cancellation ignored"); } catch (OperationCanceledException) { }
        try { using var process = Process.GetProcessById(pid); Require(process.HasExited, "Cancelled child still running"); } catch (ArgumentException) { }
    }
    static async Task Native(string app, string root)
    {
        var project = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../"));
        string fixture = Path.Combine(project, "vendor/native-fixture");
        var tools = Toolchain.Load(Path.Combine(app, "Contents/Resources/tools/toolchain.json"));
        await RenderOnly(tools.Renderer, fixture, root);
        string input = Path.Combine(fixture, "fixture.ass"), fonts = Path.Combine(fixture, "字体目录 测试");
        var service = new ConversionService(tools);
        var outputs = await service.ConvertAsync(input, new ConversionOptions(Path.Combine(root, "both"), fonts, Format: OutputFormat.Both), new HashSet<string>(), Console.WriteLine, CancellationToken.None);
        Require(outputs.Count == 2, "Native both output missing");
        string executable = Path.Combine(app, "Contents/MacOS/SupCraft");
        await new ToolRunner().RunAsync(executable, ["--convert", "--input", input, "--output", Path.Combine(root, "bundle-cli"), "--fonts", fonts, "--format", "both", "--fps", "23.976", "--gpu"], root, null, Console.WriteLine, CancellationToken.None);
        string localInput = Path.Combine(root, "source output.ass"); File.Copy(input, localInput);
        await new ToolRunner().RunAsync(executable, ["--convert", "--input", localInput, "--fonts", fonts, "--format", "bdn"], root, null, Console.WriteLine, CancellationToken.None);
        ConversionService.ValidateBdn(Path.Combine(root, "source output.xml"));
        Console.WriteLine("PASS: native packaged CLI, SUP + BDN, directory fonts, CPU default, GPU opt-in, source-directory output.");
    }
    static async Task RenderOnly(string renderer, string fixture, string root)
    {
        string input = Path.Combine(fixture, "fixture.ass"), fonts = Path.Combine(fixture, "字体目录 测试");
        Require(!FontCatalog.Create(null).Available("SupCraftMacFixture"), "Fixture was already installed");
        Require(FontCatalog.Create(fonts).Available("SupCraftMacFixture"), "Directory font alias not recognized");
        var service = new ConversionService(new Toolchain(renderer, renderer, renderer));
        var fallback = await service.ConvertAsync(input, new ConversionOptions(Path.Combine(root, "fallback"), null, Format: OutputFormat.Bdn, PalettePng: false), new HashSet<string>(), Console.WriteLine, CancellationToken.None);
        var selected = await service.ConvertAsync(input, new ConversionOptions(Path.Combine(root, "selected"), fonts, Format: OutputFormat.Bdn, PalettePng: false), new HashSet<string>(), Console.WriteLine, CancellationToken.None);
        string FirstImage(string xml) => Path.Combine(Path.GetDirectoryName(xml)!, XDocument.Load(xml).Descendants("Graphic").First().Value);
        Require(!File.ReadAllBytes(FirstImage(fallback[0])).SequenceEqual(File.ReadAllBytes(FirstImage(selected[0]))), "Directory font did not affect real rendering");
        var palette = await service.ConvertAsync(input, new ConversionOptions(Path.Combine(root, "palette"), fonts, Height: 720, Format: OutputFormat.Bdn), new HashSet<string>(), Console.WriteLine, CancellationToken.None);
        Require(File.ReadAllBytes(FirstImage(palette[0]))[25] == 3, "Palette BDN was not indexed PNG");
        var high = await service.ConvertAsync(input, new ConversionOptions(Path.Combine(root, "high-native"), fonts, Height: 2160, Format: OutputFormat.Bdn), new HashSet<string>(), Console.WriteLine, CancellationToken.None);
        Require(XDocument.Load(high[0]).Descendants("Format").Single().Attribute("VideoFormat")!.Value == "2160p", "Native high BDN missing");
        Require(!FontCatalog.Create(null).Available("SupCraftMacFixture"), "Font was permanently registered");
        Console.WriteLine("PASS: actual libass font-directory render, palette PNG, 2160p BDN and no font installation.");
    }
    static async Task CheckEncodingRoutes(string root, string source, Toolchain tools)
    {
        var normal = new ConversionOptions(Path.Combine(root, "routes"), null);
        async Task Check(ConversionOptions options, bool expectFast, bool expectSuper, bool fail = false, bool gaps = false)
        {
            var runner = new FakeRunner { Animated = true, FailWorker = fail, Gaps = gaps };
            var outputs = await new ConversionService(tools, runner).ConvertAsync(source, options, [], _ => { }, CancellationToken.None);
            Require(runner.Fast == expectFast && runner.Super == expectSuper, "Unexpected encoder route " + options);
            Require(outputs.Count == (options.Format == OutputFormat.Both ? 2 : 1), "Missing route outputs");
        }
        await Check(normal, true, false);
        await Check(normal with { Format = OutputFormat.Both, Height = 720 }, true, false);
        await Check(normal with { FastEffects = false }, false, true);
        await Check(normal with { Hdr = true }, false, true);
        await Check(normal with { UseGpu = true }, false, true);
        await Check(normal with { Format = OutputFormat.Bdn }, false, false);
        await Check(normal, true, true, fail: true);
        await Check(normal, false, true, gaps: true);
        Console.WriteLine("PASS: dense effects, SDR, HDR, GPU, BDN, gaps, opt-out and SUPer fallback.");
    }

    sealed class FakeRunner : IToolRunner
    {
        public int Renders; public bool ConfiguredGpu;
        public bool Animated, FailWorker, Gaps, Fast, Super;
        public readonly List<string> RendererArguments = new List<string>(), EncoderArguments = new List<string>();
        public Task RunAsync(string executable, IReadOnlyList<string> arguments, string work, IReadOnlyDictionary<string, string>? environment, Action<string> log, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (environment == null)
            {
                Renders++; RendererArguments.AddRange(arguments); string image = Path.Combine(work, "image.png"); using var bitmap = new SKBitmap(40, 20); bitmap.Erase(SKColors.White); using var encoded = SKImage.FromBitmap(bitmap).Encode(SKEncodedImageFormat.Png, 100); File.WriteAllBytes(image, encoded.ToArray());
                if (Animated)
                {
                    string Tc(int i) => FormattableString.Invariant($"00:00:{i / 24:00}:{i % 24:00}");
                    var format = new XElement("Format", new XAttribute("VideoFormat", arguments[1]),
                        new XAttribute("FrameRate", "23.976"), new XAttribute("DropFrame", "False"));
                    var events = Enumerable.Range(0, 48).Select(i => new XElement("Event",
                        new XAttribute("InTC", Tc(i * 2)), new XAttribute("OutTC", Tc(i * 2 + (Gaps ? 1 : 2))),
                        new XElement("Graphic", "image.png")));
                    new XDocument(new XElement("BDN", new XElement("Description", format),
                        new XElement("Events", events))).Save(Path.Combine(work, "bdn.xml"));
                    return Task.CompletedTask;
                }
                string tail = Renders == 1 ? "00:00:00:12" : "00:00:03:05";
                new XDocument(new XElement("BDN", new XElement("Description", new XElement("Format", new XAttribute("VideoFormat", "1080p"))), new XElement("Events", new XElement("Event", new XAttribute("OutTC", tail), new XElement("Graphic", new XAttribute("Width", 40), new XAttribute("Height", 20), new XAttribute("X", 10), new XAttribute("Y", 10), "image.png"))))).Save(Path.Combine(work, "bdn.xml"));
            }
            else
            {
                EncoderArguments.AddRange(arguments);
                if (arguments.Contains(FramePgs.Command))
                {
                    Fast = true;
                    if (FailWorker) throw new ConversionException("test", "forced worker failure");
                }
                else
                {
                    Super = true;
                    string config = File.ReadAllText(environment["SUPCRAFT_JOB_CONFIG"]);
                    ConfiguredGpu = config.Contains("use_gpu=1");
                }
                byte[] data = new byte[13]; data[0] = (byte)'P'; data[1] = (byte)'G'; BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(2, 4), 4 * 90000); File.WriteAllBytes(arguments[^1], data);
            }
            return Task.CompletedTask;
        }
    }
}
