using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SupCraft.Media;

namespace MediaChecks;

internal static class Program
{
    private static int _checks;
    private static int _failures;

    private static int Main(string[] args)
    {
        if (args.Length < 3 || args.Length > 4)
        {
            Console.Error.WriteLine("用法: MediaChecks <7条字幕.sup> <样片.mkv> <对应单条.sup> [mkvmerge绝对路径]");
            return 2;
        }

        string supAll = Path.GetFullPath(args[0]);
        string video = Path.GetFullPath(args[1]);
        string supOne = Path.GetFullPath(args[2]);
        string? tool = args.Length == 4 ? args[3] : null;

        foreach (string p in new[] { supAll, video, supOne })
        {
            if (!File.Exists(p))
            {
                Console.Error.WriteLine("输入文件不存在: " + p);
                return 2;
            }
        }

        if (tool != null && (!Path.IsPathRooted(tool) || !File.Exists(tool)))
        {
            Console.Error.WriteLine("mkvmerge 路径必须是存在的绝对路径: " + tool);
            return 2;
        }

        string[] watched = { supAll, video, supOne };
        string[] before = new string[watched.Length];
        for (int i = 0; i < watched.Length; i++) before[i] = HashFile(watched[i]);

        string tempRoot = Path.Combine(Path.GetTempPath(), "SupCraftMediaChecks-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);

        Section("语言", TestLanguages);
        Section("PGS 解析与渲染", () => TestPgs(supAll, supOne, tempRoot));
        Section("扫描与配对", () => TestScanAndMatch(tempRoot));
        if (tool != null) Section("MKV 封装", () => TestMux(tool, video, supAll, tempRoot));

        Console.WriteLine("[输入完整性]");
        for (int i = 0; i < watched.Length; i++)
        {
            string after = HashFile(watched[i]);
            Check(after == before[i], "输入文件未被修改: " + Path.GetFileName(watched[i]));
        }

        Console.WriteLine();
        Console.WriteLine(_failures == 0 ? $"全部通过 ({_checks} 项检查)" : $"失败 {_failures} 项 / 共 {_checks} 项检查");
        if (_failures == 0)
        {
            try { Directory.Delete(tempRoot, true); } catch { }
        }
        else
        {
            Console.WriteLine("临时目录保留以便排查: " + tempRoot);
        }

        return _failures == 0 ? 0 : 1;
    }

    // ---------------------------------------------------------------- 语言

    private static void TestLanguages()
    {
        string[] codes = DesktopMux.LanguageCodes;
        Check(codes != null && codes.Length > 0, "LanguageCodes 非空");
        if (codes == null || codes.Length == 0) return;

        Check(codes[0] == "zh-Hans", "默认语言 LanguageCodes[0] == zh-Hans（实际 " + codes[0] + "）");
        Check(codes.Contains("zh-Hans"), "LanguageCodes 含 zh-Hans");
        Check(codes.Contains("en"), "LanguageCodes 含 en");
        Check(codes.Distinct(StringComparer.Ordinal).Count() == codes.Length, "LanguageCodes 无重复");

        bool namesOk = true;
        foreach (string code in codes)
        {
            string name = DesktopMux.LanguageName(code);
            if (string.IsNullOrWhiteSpace(name) || name == code) namesOk = false;
        }
        Check(namesOk, "每个语言代码都有可读名称");

        string zh = DesktopMux.LanguageName("zh-Hans");
        Check(!string.IsNullOrWhiteSpace(zh), "LanguageName(zh-Hans) 非空: " + zh);
        Check(zh == "简体中文", "LanguageName(zh-Hans) 为 简体中文（实际 " + zh + "）");

        string ptBr = DesktopMux.LanguageName("pt-BR");
        Check(ptBr == "pt-BR", "LanguageName 支持自定义 BCP47 pt-BR（实际 " + ptBr + "）");
        Check(DesktopMux.LanguageName("pt-br") == "pt-BR", "LanguageName 将自定义语言规范化为 pt-BR");
        Check(DesktopMux.LanguageName("") == "简体中文" && DesktopMux.LanguageName(null) == "简体中文",
            "空语言按默认简体中文处理");
    }

    // ---------------------------------------------------------------- PGS

    private static void TestPgs(string supAll, string supOne, string tempRoot)
    {
        List<ExpectedCue> expected = ParseSup(supAll, out int canvasW, out int canvasH);
        Check(expected.Count == 7, "独立解析出 7 条字幕（实际 " + expected.Count + "）");

        using PgsDocument doc = PgsDocument.Open(supAll, CancellationToken.None);
        Check(doc.Count == 7, "PgsDocument.Count == 7（实际 " + doc.Count + "）");
        Check(doc.Count == expected.Count, "Count 与独立解析一致");
        if (expected.Count > 0)
            Check(doc.Width == canvasW && doc.Height == canvasH, $"画布 {doc.Width}x{doc.Height} 与 PCS {canvasW}x{canvasH} 一致");
        else
            Check(doc.Width > 0 && doc.Height > 0, $"画布尺寸有效 {doc.Width}x{doc.Height}");

        int n = Math.Min(doc.Count, expected.Count);
        long prevEnd = long.MinValue;
        for (int i = 0; i < n; i++)
        {
            PgsCue cue = doc.GetCue(i);
            ExpectedCue e = expected[i];
            Check(cue.StartMs >= 0 && cue.EndMs > cue.StartMs, $"字幕 {i} 时间有效 [{cue.StartMs}, {cue.EndMs}] ms");
            Check(Math.Abs(cue.StartMs - e.StartMs) <= 1, $"字幕 {i} StartMs {cue.StartMs} ≈ {e.StartMs}");
            if (e.EndMs > e.StartMs)
                Check(Math.Abs(cue.EndMs - e.EndMs) <= 1, $"字幕 {i} EndMs {cue.EndMs} ≈ {e.EndMs}");
            Check(cue.Forced == e.Forced, $"字幕 {i} Forced={cue.Forced} 与 PCS 一致");
            if (i > 0) Check(cue.StartMs >= prevEnd, $"字幕 {i} 不早于上一条结束时间");
            prevEnd = cue.EndMs;
        }

        var cache = new Dictionary<int, (int W, int H, byte[] Pixels)>();
        bool sawPartial = false;
        bool sawStraight = false;
        for (int i = 0; i < doc.Count; i++)
        {
            PgsImage img = doc.Render(i, CancellationToken.None);
            string? err = ValidateImage(img, doc.Width, doc.Height, ref sawPartial, ref sawStraight);
            Check(err == null, err == null
                ? $"字幕 {i} 渲染 {img.Width}x{img.Height}，像素非空且透明边已裁"
                : $"字幕 {i} 渲染失败: {err}");
            if (img.Bgra != null)
                cache[i] = (img.Width, img.Height, (byte[])img.Bgra.Clone());
        }
        Check(cache.Count == doc.Count && cache.Count > 0, $"实际解码全部 {doc.Count} 条字幕");
        int distinct = cache.Values
            .Select(v => $"{v.W}x{v.H}:" + Convert.ToHexString(SHA256.HashData(v.Pixels)))
            .Distinct(StringComparer.Ordinal)
            .Count();
        Check(distinct > 1, $"不同字幕解码出不同图像（{distinct} 种）");
        // 样片中的半透明像素可能只是黑色描边，不能据此判断直通 BGRA；
        // 用已知半透明白色的合成 SUP 单独验证。

        // 重复按需渲染：乱序、重复、间隔其他条之后，结果必须与首次完全一致。
        bool repeatOk = true;
        string repeatDetail = "";
        var probes = new List<int>();
        if (doc.Count > 0)
        {
            probes.Add(doc.Count - 1);
            probes.Add(0);
            probes.Add(doc.Count / 2);
            probes.Add(0);
            probes.Add(doc.Count - 1);
            probes.Add(doc.Count / 2);
        }
        foreach (int idx in probes)
        {
            PgsImage again = doc.Render(idx, CancellationToken.None);
            var first = cache[idx];
            if (again.Bgra == null || again.Width != first.W || again.Height != first.H ||
                !again.Bgra.AsSpan().SequenceEqual(first.Pixels))
            {
                repeatOk = false;
                repeatDetail = $"（字幕 {idx} 不一致）";
                break;
            }
        }
        Check(repeatOk && probes.Count > 0, "重复按需渲染结果稳定" + repeatDetail);

        // 取消
        using (var cts = new CancellationTokenSource())
        {
            cts.Cancel();
            bool openCanceled = false;
            try
            {
                using PgsDocument _ = PgsDocument.Open(supAll, cts.Token);
            }
            catch (OperationCanceledException) { openCanceled = true; }
            Check(openCanceled, "Open 响应已取消的 token（OperationCanceledException）");

            bool renderCanceled = false;
            try { doc.Render(0, cts.Token); }
            catch (OperationCanceledException) { renderCanceled = true; }
            Check(renderCanceled, "Render 响应已取消的 token（OperationCanceledException）");
        }

        // 越界与损坏文件
        ExpectThrows("GetCue(-1) 抛异常", () => doc.GetCue(-1));
        ExpectThrows("GetCue(Count) 抛异常", () => doc.GetCue(doc.Count));
        ExpectThrows("Render(-1) 抛异常", () => doc.Render(-1, CancellationToken.None));
        ExpectThrows("Render(Count) 抛异常", () => doc.Render(doc.Count, CancellationToken.None));

        string missing = Path.Combine(tempRoot, "missing-" + Guid.NewGuid().ToString("N") + ".sup");
        ExpectThrows("Open 不存在的文件抛异常", () => PgsDocument.Open(missing, CancellationToken.None));

        string badSup = Path.Combine(tempRoot, "probe-bad.sup");
        File.WriteAllBytes(badSup, MakeGarbage(1024));
        bool rejected = false;
        string how = "";
        try
        {
            using PgsDocument bad = PgsDocument.Open(badSup, CancellationToken.None);
            if (bad.Count == 0) { rejected = true; how = "Count==0"; }
            else
            {
                try { bad.Render(0, CancellationToken.None); }
                catch (Exception) { rejected = true; how = "Render 抛异常"; }
            }
        }
        catch (Exception) { rejected = true; how = "Open 抛异常"; }
        Check(rejected, "损坏的 SUP 被拒绝或不可解码" + (how.Length > 0 ? "（" + how + "）" : ""));

        // 对应单条字幕
        List<ExpectedCue> oneExpected = ParseSup(supOne, out int oneW, out int oneH);
        using (PgsDocument one = PgsDocument.Open(supOne, CancellationToken.None))
        {
            Check(one.Count == 1 && oneExpected.Count == 1, $"单条 SUP Count == 1（实际 {one.Count}）");
            PgsCue cue = one.GetCue(0);
            Check(cue.StartMs >= 0 && cue.EndMs > cue.StartMs, $"单条字幕时间有效 [{cue.StartMs}, {cue.EndMs}] ms");
            if (oneExpected.Count > 0)
            {
                Check(Math.Abs(cue.StartMs - oneExpected[0].StartMs) <= 1 && (oneExpected[0].EndMs <= oneExpected[0].StartMs || Math.Abs(cue.EndMs - oneExpected[0].EndMs) <= 1),
                    "单条字幕时间与独立解析一致");
                Check(cue.Forced == oneExpected[0].Forced, "单条字幕 Forced 与 PCS 一致");
                Check(one.Width == oneW && one.Height == oneH, $"单条画布 {one.Width}x{one.Height} 与 PCS 一致");
            }
            PgsImage img = one.Render(0, CancellationToken.None);
            bool sp = false, st = false;
            string? err = ValidateImage(img, one.Width, one.Height, ref sp, ref st);
            Check(err == null, err == null ? $"单条字幕渲染 {img.Width}x{img.Height}，像素非空且透明边已裁" : "单条字幕渲染失败: " + err);
        }

        // 额外合成一条已知半透明白色的 SUP，专门验证 BGRA 直通（未预乘）。
        string synSup = Path.Combine(tempRoot, "probe-translucent-white.sup");
        File.WriteAllBytes(synSup, MakeTranslucentWhiteSup());
        using (PgsDocument syn = PgsDocument.Open(synSup, CancellationToken.None))
        {
            Check(syn.Count == 1, $"合成半透明白色 SUP Count == 1（实际 {syn.Count}）");
            if (syn.Count > 0)
            {
                PgsImage img = syn.Render(0, CancellationToken.None);
                bool synPartial = false, synStraight = false;
                string? err = ValidateImage(img, syn.Width, syn.Height, ref synPartial, ref synStraight);
                Check(err == null, err == null ? $"合成半透明白色渲染 {img.Width}x{img.Height}" : "合成半透明白色渲染失败: " + err);
                Check(synPartial && synStraight, "合成半透明白色颜色分量大于 alpha（BGRA 直通未预乘）");
                byte[]? px = img.Bgra;
                bool exact = px != null && img.Width == 4 && img.Height == 4 && px.Length == 4 * 4 * 4;
                if (exact && px != null)
                {
                    for (int o = 0; o < px.Length; o += 4)
                    {
                        if (px[o] != 255 || px[o + 1] != 255 || px[o + 2] != 255 || px[o + 3] != 128)
                        {
                            exact = false;
                            break;
                        }
                    }
                }
                Check(exact, "合成半透明白色像素保持 BGRA(255,255,255,128)");
            }
        }
    }

    private static string? ValidateImage(PgsImage img, int docW, int docH, ref bool sawPartial, ref bool sawStraight)
    {
        if (img.Width <= 0 || img.Height <= 0) return $"尺寸无效 {img.Width}x{img.Height}";
        if (img.Width > docW || img.Height > docH) return $"尺寸 {img.Width}x{img.Height} 超出画布 {docW}x{docH}";
        byte[]? px = img.Bgra;
        if (px == null) return "Bgra 为 null";
        long need = (long)img.Width * img.Height * 4;
        if (px.Length != need) return $"Bgra 长度 {px.Length} != {need}";

        int w = img.Width, h = img.Height;
        bool visible = false, top = false, bottom = false, left = false, right = false;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int o = (y * w + x) * 4;
                int b = px[o], g = px[o + 1], r = px[o + 2], a = px[o + 3];
                if (a == 0) continue;
                visible = true;
                if (y == 0) top = true;
                if (y == h - 1) bottom = true;
                if (x == 0) left = true;
                if (x == w - 1) right = true;
                if (a < 255)
                {
                    sawPartial = true;
                    if (b > a || g > a || r > a) sawStraight = true;
                }
            }
        }
        if (!visible) return "没有任何非透明像素";
        if (!(top && bottom && left && right)) return $"透明边未裁除(T={top},B={bottom},L={left},R={right})";
        return null;
    }

    private readonly record struct ExpectedCue(long StartMs, long EndMs, bool Forced);

    // 独立按 PGS 段结构解析 PCS，得到预期时间、画布与 Forced 标记。
    private static List<ExpectedCue> ParseSup(string path, out int canvasW, out int canvasH)
    {
        byte[] d = File.ReadAllBytes(path);
        var cues = new List<ExpectedCue>();
        canvasW = 0;
        canvasH = 0;
        bool haveDims = false, open = false, forced = false;
        uint startPts = 0, lastPts = 0;
        int pos = 0;
        while (pos + 13 <= d.Length)
        {
            if (d[pos] != 0x50 || d[pos + 1] != 0x47) { pos++; continue; }
            uint pts = ReadU32(d, pos + 2);
            byte type = d[pos + 10];
            int size = (d[pos + 11] << 8) | d[pos + 12];
            int payload = pos + 13;
            if (payload + size > d.Length) break;
            lastPts = pts;
            if (type == 0x16 && size >= 11)
            {
                int w = (d[payload] << 8) | d[payload + 1];
                int h = (d[payload + 2] << 8) | d[payload + 3];
                if (!haveDims && w > 0 && h > 0) { canvasW = w; canvasH = h; haveDims = true; }
                int count = d[payload + 10];
                bool anyForced = false;
                for (int k = 0; k < count; k++)
                {
                    int o = payload + 11 + k * 8;
                    if (o + 4 <= payload + size && (d[o + 3] & 0x40) != 0) anyForced = true;
                }
                if (count > 0)
                {
                    if (open) cues.Add(new ExpectedCue(PtsMs(startPts), PtsMs(pts), forced));
                    open = true;
                    startPts = pts;
                    forced = anyForced;
                }
                else if (open)
                {
                    cues.Add(new ExpectedCue(PtsMs(startPts), PtsMs(pts), forced));
                    open = false;
                }
            }
            pos = payload + size;
        }
        if (open) cues.Add(new ExpectedCue(PtsMs(startPts), PtsMs(lastPts), forced));
        return cues;
    }

    private static uint ReadU32(byte[] d, int o) =>
        ((uint)d[o] << 24) | ((uint)d[o + 1] << 16) | ((uint)d[o + 2] << 8) | d[o + 3];

    private static long PtsMs(uint pts) => (long)Math.Round(pts / 90.0, MidpointRounding.AwayFromZero);

    private static byte[] MakeTranslucentWhiteSup()
    {
        // 4x4 半透明白色对象：Y=235、Cb=Cr=128、alpha=128，
        // 正确直通 BGRA 应为 (255,255,255,128)，预乘则会得到约 (128,128,128,128)。
        byte[] rle = new byte[20];
        for (int y = 0; y < 4; y++)
        {
            int o = y * 5;
            rle[o] = 0x00;      // 转义码
            rle[o + 1] = 0x84;  // 长度 4，带颜色字节
            rle[o + 2] = 0x01;  // 调色板索引 1
            rle[o + 3] = 0x00;  // 行结束
            rle[o + 4] = 0x00;
        }

        byte[] pcsShow = { 0, 4, 0, 4, 0x10, 0, 0, 0x80, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0 };
        byte[] wds = { 1, 0, 0, 0, 0, 0, 0, 4, 0, 4 };
        byte[] pds = { 0, 0, 1, 235, 128, 128, 128 };
        byte[] ods = new byte[11 + rle.Length];
        ods[0] = 0;
        ods[1] = 0;
        ods[2] = 0;
        ods[3] = 0xC0;
        int declared = 4 + rle.Length;
        ods[4] = (byte)(declared >> 16);
        ods[5] = (byte)(declared >> 8);
        ods[6] = (byte)declared;
        ods[7] = 0;
        ods[8] = 4;
        ods[9] = 0;
        ods[10] = 4;
        Buffer.BlockCopy(rle, 0, ods, 11, rle.Length);
        byte[] pcsClear = { 0, 4, 0, 4, 0x10, 0, 1, 0x00, 0, 0, 0 };
        byte[] empty = new byte[0];

        using (var ms = new MemoryStream())
        {
            void WriteSegment(uint pts, byte type, byte[] payload)
            {
                ms.WriteByte(0x50);
                ms.WriteByte(0x47);
                for (int shift = 24; shift >= 0; shift -= 8) ms.WriteByte((byte)(pts >> shift));
                for (int shift = 24; shift >= 0; shift -= 8) ms.WriteByte((byte)(pts >> shift));
                ms.WriteByte(type);
                ms.WriteByte((byte)(payload.Length >> 8));
                ms.WriteByte((byte)payload.Length);
                ms.Write(payload, 0, payload.Length);
            }

            WriteSegment(90000, 0x16, pcsShow);
            WriteSegment(90000, 0x17, wds);
            WriteSegment(90000, 0x14, pds);
            WriteSegment(90000, 0x15, ods);
            WriteSegment(90000, 0x80, empty);
            WriteSegment(180000, 0x16, pcsClear);
            WriteSegment(180000, 0x80, empty);
            return ms.ToArray();
        }
    }

    // ---------------------------------------------------------------- 扫描与配对

    private static void TestScanAndMatch(string tempRoot)
    {
        string dir = Path.Combine(tempRoot, "scan");
        Directory.CreateDirectory(dir);
        string[] names = { "alpha.mkv", "beta.mkv", "gamma.sup", "note.txt" };
        foreach (string name in names) File.WriteAllBytes(Path.Combine(dir, name), new byte[] { 1, 2, 3 });

        string[] mkv = DesktopMux.Scan(dir, ".mkv");
        string[] sup = DesktopMux.Scan(dir, ".sup");
        string[] txt = DesktopMux.Scan(dir, ".txt");
        string[] none = DesktopMux.Scan(dir, ".ass");

        Check(SetEquals(mkv, Path.Combine(dir, "alpha.mkv"), Path.Combine(dir, "beta.mkv")), "Scan(.mkv) 返回绝对路径且仅含 .mkv");
        Check(SetEquals(sup, Path.Combine(dir, "gamma.sup")), "Scan(.sup) 返回绝对路径且仅含 .sup");
        Check(SetEquals(txt, Path.Combine(dir, "note.txt")), "Scan 支持任意带点扩展名(.txt)");
        Check(none != null && none.Length == 0, "Scan 无匹配时返回空数组");
        Check(mkv.All(Path.IsPathRooted) && sup.All(Path.IsPathRooted), "Scan 结果是绝对路径");

        string relDir = Path.GetRelativePath(Directory.GetCurrentDirectory(), dir);
        string[] rel = DesktopMux.Scan(relDir, ".sup");
        Check(rel != null && rel.Length == 1 && Path.IsPathRooted(rel[0]) && Path.GetFileName(rel[0]) == "gamma.sup",
            "Scan 传相对目录时仍返回绝对路径");

        string vdir = Path.Combine(tempRoot, "match");
        Directory.CreateDirectory(vdir);
        string V(string name) => Path.Combine(vdir, name);
        string S(string name) => Path.Combine(vdir, name);

        // 同名 exact、关键词 keyword、无匹配 none
        MuxPair[] pairs = DesktopMux.Match(
            new[] { V("Exact.mkv"), V("Keyword.mkv"), V("Lonely.mkv") },
            new[] { S("Exact.sup"), S("Keyword.extra.sup") });
        Check(pairs != null && pairs.Length == 3, "Match 为每条视频返回一项");
        if (pairs != null && pairs.Length == 3)
        {
            var byVideo = pairs.ToDictionary(p => p.Video);
            Check(byVideo.ContainsKey(V("Exact.mkv")) && byVideo.ContainsKey(V("Keyword.mkv")) && byVideo.ContainsKey(V("Lonely.mkv")),
                "Match 结果覆盖全部输入视频且 Video 保持原路径");
            if (byVideo.TryGetValue(V("Exact.mkv"), out MuxPair? pExact))
            {
                Check(pExact.MatchKind == "exact" && pExact.Subtitle == S("Exact.sup"),
                    $"同名配对 exact（实际 {pExact.MatchKind}, '{pExact.Subtitle}'）");
            }
            if (byVideo.TryGetValue(V("Keyword.mkv"), out MuxPair? pKeyword))
            {
                Check(pKeyword.MatchKind == "keyword" && pKeyword.Subtitle == S("Keyword.extra.sup"),
                    $"关键词配对 keyword（实际 {pKeyword.MatchKind}, '{pKeyword.Subtitle}'）");
            }
            if (byVideo.TryGetValue(V("Lonely.mkv"), out MuxPair? pNone))
            {
                Check(pNone.MatchKind == "none" && pNone.Subtitle == "",
                    $"无匹配配对 none 且 Subtitle 为空（实际 {pNone.MatchKind}, '{pNone.Subtitle}'）");
            }
        }

        // 歧义：同一视频有多个关键词候选
        MuxPair[] amb = DesktopMux.Match(
            new[] { V("Dup.mkv") },
            new[] { S("Dup.one.sup"), S("Dup.two.sup") });
        Check(amb != null && amb.Length == 1 && amb[0].MatchKind == "ambiguous" && amb[0].Subtitle == "",
            $"多候选歧义 ambiguous 且 Subtitle 为空（实际 {(amb != null && amb.Length == 1 ? amb[0].MatchKind + ", '" + amb[0].Subtitle + "'" : "长度异常")}）");

        MuxPair[] empty = DesktopMux.Match(new[] { V("Only.mkv") }, Array.Empty<string>());
        Check(empty != null && empty.Length == 1 && empty[0].MatchKind == "none" && empty[0].Subtitle == "",
            "没有字幕时配对为 none");
    }

    private static bool SetEquals(string[]? actual, params string[] expected)
    {
        if (actual == null || actual.Length != expected.Length) return false;
        string[] a = actual.Select(Path.GetFullPath).OrderBy(x => x, StringComparer.Ordinal).ToArray();
        string[] e = expected.Select(Path.GetFullPath).OrderBy(x => x, StringComparer.Ordinal).ToArray();
        return a.SequenceEqual(e, StringComparer.Ordinal);
    }

    // ---------------------------------------------------------------- MKV 封装

    private static void TestMux(string tool, string videoSrc, string supSrc, string tempRoot)
    {
        string found = DesktopMux.FindTool();
        Check(found != null, "FindTool 返回非 null 字符串");
        if (!string.IsNullOrEmpty(found))
            Check(Path.IsPathRooted(found) && File.Exists(found), "FindTool 返回值是存在的绝对路径: " + found);
        else
            Console.WriteLine("  INFO 当前 PATH 未找到 mkvmerge，FindTool 返回空字符串");

        string inDir = Path.Combine(tempRoot, "mux-in");
        string outDir = Path.Combine(tempRoot, "mux-out");
        string defDir = Path.Combine(tempRoot, "mux-default");
        string collDir = Path.Combine(tempRoot, "mux-collision");
        string badOutDir = Path.Combine(tempRoot, "mux-bad-out");
        string cancelDir = Path.Combine(tempRoot, "mux-cancel-out");
        foreach (string d in new[] { inDir, outDir, defDir, collDir, badOutDir, cancelDir }) Directory.CreateDirectory(d);

        string video = Path.Combine(inDir, Path.GetFileName(videoSrc));
        string sub = Path.Combine(inDir, Path.GetFileName(supSrc));
        File.Copy(videoSrc, video, true);
        File.Copy(supSrc, sub, true);
        string videoFull = Path.GetFullPath(video);
        string videoHash0 = HashFile(video);
        string subHash0 = HashFile(sub);

        var logs = new List<string>();
        Action<string> log = msg => { if (msg != null) lock (logs) logs.Add(msg); };

        // 样片基线：1 视频 + 1 音频 + 1 条默认 SRT + 1 附件 + 1 章节。
        MkvInfo original = InspectMkv(tool, video);
        Check(original.Video == 1, $"样片含 1 条视频轨（实际 {original.Video}）");
        Check(original.Audio == 1, $"样片含 1 条音频轨（实际 {original.Audio}）");
        Check(original.SubCount == 1 && IsSrt(original.Subs[0]) && original.Subs[0].Default == true,
            $"样片原有 1 条默认 SRT 字幕轨（实际 {original.SubCount}，默认={FormatFlag(original.SubCount > 0 ? original.Subs[0].Default : null)}）");
        Check(original.AttachmentCount == 1, $"样片含 1 个附件（实际 {original.AttachmentCount}）");
        Check(original.ChapterEntryCount == 1, $"样片含 1 个章节条目（实际 {original.ChapterEntryCount}）");

        // 语言等价映射反例：language_ietf 与原语言不相符时必须拒绝。
        var langBase = new MkvTrackInfo { Type = "video", Codec = "AVC", Lang = "eng", Ietf = "", TrackName = "x" };
        var langSame = new MkvTrackInfo { Type = "video", Codec = "AVC", Lang = "eng", Ietf = "en", TrackName = "x" };
        var langDiff = new MkvTrackInfo { Type = "video", Codec = "AVC", Lang = "eng", Ietf = "fr", TrackName = "x" };
        Check(SameTrack(langBase, langSame), "SameTrack 认可 language=eng 无 language_ietf 与 language_ietf=en 等价");
        Check(!SameTrack(langBase, langDiff), "SameTrack 拒绝 language_ietf 与原语言不相符的轨道");

        // 1) 另存 + pt-BR 自定义语言：输出到 outputParent/已封装，保留原轨/附件/章节并新增唯一默认非强制 PGS。
        string out1 = Path.GetFullPath(DesktopMux.Run(tool, video, sub, outDir, "pt-BR", false, log, CancellationToken.None));
        string outDirMux = Path.Combine(Path.GetFullPath(outDir), "已封装");
        Check(Path.IsPathRooted(out1), "Run 返回成品绝对路径");
        Check(File.Exists(out1) && new FileInfo(out1).Length > 0, "成品存在且非空: " + Path.GetFileName(out1));
        Check(string.Equals(Path.GetExtension(out1), ".mkv", StringComparison.OrdinalIgnoreCase), "成品扩展名为 .mkv");
        Check(string.Equals(Path.GetDirectoryName(out1), outDirMux, StringComparison.Ordinal),
            $"成品位于 outputParent/已封装 目录（实际 {Path.GetDirectoryName(out1)}，期望 {outDirMux}）");
        Check(!string.Equals(out1, videoFull, StringComparison.Ordinal), "另存路径不同于原片副本路径");
        Check(HashFile(video) == videoHash0, "另存后原片(副本)哈希未变");
        lock (logs) Check(logs.Count > 0, $"log 回调收到 {logs.Count} 条输出");

        MkvInfo info1 = InspectMkv(tool, out1);
        CheckMuxedOutput(info1, original, "pt-BR 另存", "pt-BR", new[] { "por", "pt" }, "pt-BR");
        string out1Hash = HashFile(out1);

        // 2) 默认语言（空值 -> zh-Hans）另存实测。
        string outDef = Path.GetFullPath(DesktopMux.Run(tool, video, sub, defDir, "", false, log, CancellationToken.None));
        string defDirMux = Path.Combine(Path.GetFullPath(defDir), "已封装");
        Check(File.Exists(outDef) && new FileInfo(outDef).Length > 0, "默认语言另存成品存在且非空");
        Check(string.Equals(Path.GetDirectoryName(outDef), defDirMux, StringComparison.Ordinal),
            $"默认语言成品位于 outputParent/已封装 目录（实际 {Path.GetDirectoryName(outDef)}）");
        Check(HashFile(video) == videoHash0, "默认语言另存后原片(副本)哈希未变");
        MkvInfo infoDef = InspectMkv(tool, outDef);
        CheckMuxedOutput(infoDef, original, "默认 zh-Hans 另存", "zh-Hans", new[] { "zho", "chi" }, "简体中文");

        // 3) 同名不覆盖：outputParent/已封装 中已有同名文件。
        string collMuxDir = Path.Combine(Path.GetFullPath(collDir), "已封装");
        Directory.CreateDirectory(collMuxDir);
        string sentinelPath = Path.Combine(collMuxDir, Path.GetFileName(out1));
        byte[] sentinel = Encoding.UTF8.GetBytes("SupCraft sentinel: must not be overwritten " + Guid.NewGuid().ToString("N"));
        File.WriteAllBytes(sentinelPath, sentinel);
        string? altPath = null;
        bool collThrew = false;
        try { altPath = DesktopMux.Run(tool, video, sub, collDir, "zh-Hans", false, log, CancellationToken.None); }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { collThrew = true; }
        Check(File.Exists(sentinelPath) && File.ReadAllBytes(sentinelPath).AsSpan().SequenceEqual(sentinel),
            "同名已存在且 overwrite=false 时已有成品未被覆盖");
        if (collThrew)
        {
            Pass("同名不覆盖时抛出异常");
        }
        else if (!string.IsNullOrWhiteSpace(altPath) && File.Exists(altPath) &&
                 string.Equals(Path.GetDirectoryName(Path.GetFullPath(altPath)), collMuxDir, StringComparison.Ordinal) &&
                 !string.Equals(Path.GetFullPath(altPath), Path.GetFullPath(sentinelPath), StringComparison.Ordinal))
        {
            Pass("同名不覆盖时在已封装目录另存为新文件: " + Path.GetFileName(altPath));
            MkvInfo infoAlt = InspectMkv(tool, Path.GetFullPath(altPath));
            CheckMuxedOutput(infoAlt, original, "同名另存", "zh-Hans", new[] { "zho", "chi" }, "简体中文");
        }
        else
        {
            Fail("同名不覆盖时既未抛异常也未在已封装目录生成不同的新文件（返回: " + (altPath ?? "null") + "）");
        }

        // 4) outputParent 就是原片所在目录：成品进入 已封装 子目录，原片副本不能被覆盖。
        string? alt2 = null;
        bool dirThrew = false;
        try { alt2 = DesktopMux.Run(tool, video, sub, inDir, "zh-Hans", false, log, CancellationToken.None); }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { dirThrew = true; }
        Check(File.Exists(video) && HashFile(video) == videoHash0, "outputParent 与视频同目录且同名时原片未被覆盖");
        string inDirMux = Path.Combine(Path.GetFullPath(inDir), "已封装");
        if (dirThrew)
        {
            Pass("同目录同名冲突时抛出异常");
        }
        else
        {
            bool alt2Ok = alt2 != null && File.Exists(alt2) &&
                string.Equals(Path.GetDirectoryName(Path.GetFullPath(alt2)), inDirMux, StringComparison.Ordinal) &&
                !string.Equals(Path.GetFullPath(alt2), videoFull, StringComparison.Ordinal);
            Check(alt2Ok, $"同目录输出位于 已封装 且不覆盖原片副本（返回: {alt2 ?? "null"}）");
            if (alt2Ok)
            {
                MkvInfo infoAlt2 = InspectMkv(tool, Path.GetFullPath(alt2!));
                CheckMuxedOutput(infoAlt2, original, "同目录另存", "zh-Hans", new[] { "zho", "chi" }, "简体中文");
            }
        }

        // 5) 英语覆盖：overwrite=true 替换视频副本本身，语言变为英语并保留原轨/附件/章节。
        string beforeOverwriteHash = HashFile(video);
        Check(beforeOverwriteHash == videoHash0, "覆盖前视频副本仍为原始内容");
        string out2 = Path.GetFullPath(DesktopMux.Run(tool, video, sub, outDir, "en", true, log, CancellationToken.None));
        string afterOverwriteHash = HashFile(video);
        Check(string.Equals(out2, videoFull, StringComparison.Ordinal),
            $"overwrite=true 覆盖视频副本本身（返回 {out2}，视频副本 {videoFull}）");
        Check(File.Exists(video), "覆盖后视频副本存在");
        Check(afterOverwriteHash != beforeOverwriteHash, "覆盖后视频副本哈希与操作前不同");
        Check(File.Exists(out1) && HashFile(out1) == out1Hash, "overwrite=true 不改动另存成品");
        MkvInfo info2 = InspectMkv(tool, videoFull);
        CheckMuxedOutput(info2, original, "英语覆盖", "en", new[] { "eng" }, "英语");
        string latestGoodHash = afterOverwriteHash;

        // 6) 坏 SUP 覆盖失败：不替换视频副本，哈希与最近一次成功覆盖结果相同。
        string badSup = Path.Combine(inDir, "bad-subtitle.sup");
        File.WriteAllBytes(badSup, MakeGarbage(1536));
        bool badThrew = false;
        string badOut = "";
        try { badOut = DesktopMux.Run(tool, video, badSup, badOutDir, "zh-Hans", true, log, CancellationToken.None); }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { badThrew = true; }
        Check(badThrew, "坏 SUP 使 Run 抛出异常");
        if (!badThrew)
        {
            bool badOutExists = !string.IsNullOrWhiteSpace(badOut) && File.Exists(badOut);
            Check(badOutExists && InspectMkv(tool, badOut).SubCount >= original.SubCount + 1,
                "坏 SUP 未抛异常时也必须生成带新增 PGS 的成品");
        }
        Check(File.Exists(video) && HashFile(video) == latestGoodHash,
            "坏 SUP 失败后原片(副本)哈希与最近成功结果相同");
        Check(File.Exists(sub) && HashFile(sub) == subHash0, "坏 SUP 测试后正常字幕副本未被修改");

        // 7) Run 取消：视频副本不被改动，哈希与最近成功结果相同。
        using (var cts = new CancellationTokenSource())
        {
            cts.Cancel();
            bool runCanceled = false;
            try { DesktopMux.Run(tool, video, sub, cancelDir, "zh-Hans", true, log, cts.Token); }
            catch (OperationCanceledException) { runCanceled = true; }
            catch (Exception ex) { Console.WriteLine("  INFO 取消抛出: " + ex.GetType().Name + ": " + ex.Message); }
            Check(runCanceled, "Run 响应已取消的 token（OperationCanceledException）");
            Check(File.Exists(video) && HashFile(video) == latestGoodHash,
                "取消后原片(副本)哈希与最近成功结果相同");
        }
    }

    private static void CheckMuxedOutput(MkvInfo info, MkvInfo original, string label, string expectedLang, string[] legacyLangs, string expectedTrackName)
    {
        Check(info.Video == original.Video && info.Audio == original.Audio,
            $"{label} 保留原视频/音频轨（视频 {info.Video}/{original.Video}，音频 {info.Audio}/{original.Audio}）");
        Check(info.AttachmentCount == original.AttachmentCount,
            $"{label} 保留 {original.AttachmentCount} 个附件（实际 {info.AttachmentCount}）");
        Check(info.ChapterEntryCount == original.ChapterEntryCount,
            $"{label} 保留 {original.ChapterEntryCount} 个章节条目（实际 {info.ChapterEntryCount}）");

        bool originalsKept = info.Tracks.Count >= original.Tracks.Count && original.Tracks.Count > 0;
        if (originalsKept)
        {
            for (int i = 0; i < original.Tracks.Count; i++)
            {
                if (!SameTrack(original.Tracks[i], info.Tracks[i])) { originalsKept = false; break; }
            }
        }
        Check(originalsKept, $"{label} 保留原有全部轨道（前 {original.Tracks.Count} 轨类型/编码/语言/名称一致）");

        MkvTrackInfo[] subs = info.Subs.ToArray();
        Check(subs.Length == original.SubCount + 1,
            $"{label} 字幕轨为原 {original.SubCount} 条 + 新增 1 条（实际 {subs.Length}）");

        bool originalDefaultOff = subs.Length >= original.SubCount && original.SubCount > 0;
        for (int i = 0; i < original.SubCount && i < subs.Length; i++)
        {
            if (subs[i].Default == true) originalDefaultOff = false;
        }
        Check(originalDefaultOff, $"{label} 原有字幕轨已取消默认（默认标志不为 true）");

        MkvTrackInfo[] pgs = subs.Where(s => s.IsPgs).ToArray();
        Check(pgs.Length == 1, $"{label} 仅新增 1 条 PGS 字幕轨（实际 {pgs.Length}）");
        if (pgs.Length == 1)
        {
            MkvTrackInfo added = pgs[0];
            Check(subs.Length > 0 && ReferenceEquals(subs[subs.Length - 1], added), $"{label} 新增 PGS 位于轨道末尾");
            Check(added.Default == true, $"{label} 新增 PGS 为默认字幕");
            Check(added.Forced != true, $"{label} 新增 PGS 为非强制字幕（forced={FormatFlag(added.Forced)}）");
            Check(LangIs(added, expectedLang, legacyLangs),
                $"{label} 新增 PGS 语言为 {expectedLang}（language={added.Lang}, language_ietf={added.Ietf}）");
            Check(string.Equals(added.TrackName, expectedTrackName, StringComparison.Ordinal),
                $"{label} 新增 PGS 轨名为 {expectedTrackName}（实际 {added.TrackName}）");
            int defaultSubs = subs.Count(s => s.Default == true);
            Check(defaultSubs == 1 && added.Default == true,
                $"{label} 唯一默认字幕轨为新增 PGS（默认字幕数 {defaultSubs}）");
        }
    }

    private sealed class MkvTrackInfo
    {
        public string Type { get; set; } = "";
        public string Codec { get; set; } = "";
        public string Lang { get; set; } = "";
        public string Ietf { get; set; } = "";
        public string TrackName { get; set; } = "";
        public bool? Default { get; set; }
        public bool? Forced { get; set; }
        public bool IsSubtitle => string.Equals(Type, "subtitles", StringComparison.OrdinalIgnoreCase) || Type == "17";
        public bool IsPgs => Codec.IndexOf("PGS", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private sealed class MkvInfo
    {
        public int Video { get; set; }
        public int Audio { get; set; }
        public int AttachmentCount { get; set; }
        public long ChapterEntryCount { get; set; }
        public List<MkvTrackInfo> Tracks { get; } = new List<MkvTrackInfo>();
        public List<MkvTrackInfo> Subs => Tracks.Where(t => t.IsSubtitle).ToList();
        public int SubCount => Tracks.Count(t => t.IsSubtitle);
    }

    private static MkvInfo InspectMkv(string tool, string file)
    {
        (int code, string stdout, string stderr) = Exec(tool, "-J", file);
        if (string.IsNullOrWhiteSpace(stdout) || !stdout.TrimStart().StartsWith("{", StringComparison.Ordinal))
            throw new InvalidOperationException($"mkvmerge -J 失败（退出码 {code}）: {stderr} {stdout}");

        using JsonDocument json = JsonDocument.Parse(stdout);
        var info = new MkvInfo();
        JsonElement root = json.RootElement;

        if (root.TryGetProperty("attachments", out JsonElement attachments) && attachments.ValueKind == JsonValueKind.Array)
            info.AttachmentCount = attachments.GetArrayLength();

        if (root.TryGetProperty("chapters", out JsonElement chapters) && chapters.ValueKind == JsonValueKind.Array)
        {
            long entries = 0;
            foreach (JsonElement chapter in chapters.EnumerateArray())
            {
                if (chapter.ValueKind == JsonValueKind.Object &&
                    chapter.TryGetProperty("num_entries", out JsonElement numEntries) &&
                    numEntries.ValueKind == JsonValueKind.Number &&
                    numEntries.TryGetInt64(out long count))
                {
                    entries += count;
                }
            }
            info.ChapterEntryCount = entries;
        }

        if (!root.TryGetProperty("tracks", out JsonElement tracks) || tracks.ValueKind != JsonValueKind.Array)
            return info;
        foreach (JsonElement t in tracks.EnumerateArray())
        {
            if (t.ValueKind != JsonValueKind.Object) continue;
            var track = new MkvTrackInfo();
            if (t.TryGetProperty("type", out JsonElement tp) && tp.ValueKind == JsonValueKind.String)
                track.Type = tp.GetString() ?? "";
            if (t.TryGetProperty("codec", out JsonElement cp) && cp.ValueKind == JsonValueKind.String)
                track.Codec = cp.GetString() ?? "";
            if (t.TryGetProperty("properties", out JsonElement props) && props.ValueKind == JsonValueKind.Object)
            {
                if (props.TryGetProperty("language", out JsonElement l) && l.ValueKind == JsonValueKind.String)
                    track.Lang = l.GetString() ?? "";
                if (props.TryGetProperty("language_ietf", out JsonElement li) && li.ValueKind == JsonValueKind.String)
                    track.Ietf = li.GetString() ?? "";
                if (props.TryGetProperty("track_name", out JsonElement tn) && tn.ValueKind == JsonValueKind.String)
                    track.TrackName = tn.GetString() ?? "";
                if (props.TryGetProperty("default_track", out JsonElement d) && (d.ValueKind == JsonValueKind.True || d.ValueKind == JsonValueKind.False))
                    track.Default = d.GetBoolean();
                if (props.TryGetProperty("forced_track", out JsonElement f) && (f.ValueKind == JsonValueKind.True || f.ValueKind == JsonValueKind.False))
                    track.Forced = f.GetBoolean();
            }
            info.Tracks.Add(track);
            if (track.Type.Equals("video", StringComparison.OrdinalIgnoreCase)) info.Video++;
            else if (track.Type.Equals("audio", StringComparison.OrdinalIgnoreCase)) info.Audio++;
        }
        return info;
    }

    private static bool SameTrack(MkvTrackInfo original, MkvTrackInfo actual) =>
        string.Equals(original.Type, actual.Type, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(original.Codec, actual.Codec, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(original.Lang, actual.Lang, StringComparison.OrdinalIgnoreCase) &&
        IetfEquivalent(original, actual) &&
        string.Equals(original.TrackName, actual.TrackName, StringComparison.Ordinal);

    private static bool IetfEquivalent(MkvTrackInfo original, MkvTrackInfo actual)
    {
        if (string.Equals(original.Ietf, actual.Ietf, StringComparison.OrdinalIgnoreCase)) return true;
        if (!string.IsNullOrEmpty(original.Ietf) || string.IsNullOrEmpty(actual.Ietf)) return false;
        string normalized;
        switch (original.Lang.ToLowerInvariant())
        {
            case "und": normalized = "und"; break;
            case "eng": normalized = "en"; break;
            default: return false;
        }
        return string.Equals(normalized, actual.Ietf, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsSrt(MkvTrackInfo track) =>
        track.Codec.IndexOf("SRT", StringComparison.OrdinalIgnoreCase) >= 0 ||
        track.Codec.IndexOf("SubRip", StringComparison.OrdinalIgnoreCase) >= 0;

    private static string FormatFlag(bool? value) => value.HasValue ? (value.Value ? "true" : "false") : "null";

    private static bool LangIs(MkvTrackInfo track, string expected, params string[] legacyCodes)
    {
        if (string.Equals(track.Ietf, expected, StringComparison.OrdinalIgnoreCase)) return true;
        if (string.Equals(track.Lang, expected, StringComparison.OrdinalIgnoreCase)) return true;
        if (string.IsNullOrEmpty(track.Ietf))
        {
            for (int i = 0; i < legacyCodes.Length; i++)
            {
                if (string.Equals(track.Lang, legacyCodes[i], StringComparison.OrdinalIgnoreCase)) return true;
            }
        }
        return false;
    }

    // ---------------------------------------------------------------- 工具方法

    private static void Section(string name, Action body)
    {
        Console.WriteLine("[" + name + "]");
        try { body(); }
        catch (Exception ex) { Fail(name + " 未捕获异常: " + ex.GetType().Name + ": " + ex.Message); }
    }

    private static void Check(bool condition, string message)
    {
        _checks++;
        if (condition)
        {
            Console.WriteLine("  PASS " + message);
        }
        else
        {
            _failures++;
            Console.WriteLine("  FAIL " + message);
        }
    }

    private static void Pass(string message) => Check(true, message);

    private static void Fail(string message) => Check(false, message);

    private static void ExpectThrows(string message, Action action)
    {
        _checks++;
        try
        {
            action();
            _failures++;
            Console.WriteLine("  FAIL " + message + "（未抛出异常）");
        }
        catch (Exception ex)
        {
            Console.WriteLine("  PASS " + message + "（" + ex.GetType().Name + "）");
        }
    }

    private static byte[] MakeGarbage(int length)
    {
        byte[] data = new byte[length];
        new Random(20261230).NextBytes(data);
        // 避免随机字节恰好出现 PGS 魔数，保持它是明确的垃圾数据。
        for (int i = 0; i + 1 < length; i++)
        {
            if (data[i] == 0x50 && data[i + 1] == 0x47) data[i + 1] = 0x00;
        }
        return data;
    }

    private static string HashFile(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        return Convert.ToHexString(SHA256.HashData(fs));
    }

    private static (int Code, string StdOut, string StdErr) Exec(string file, params string[] args)
    {
        var psi = new ProcessStartInfo
        {
            FileName = file,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (string a in args) psi.ArgumentList.Add(a);
        using var p = new Process { StartInfo = psi };
        if (!p.Start()) throw new InvalidOperationException("无法启动进程: " + file);
        Task<string> outTask = p.StandardOutput.ReadToEndAsync();
        Task<string> errTask = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(120_000))
        {
            try { p.Kill(true); } catch { }
            throw new TimeoutException("进程超时: " + file);
        }
        return (p.ExitCode, outTask.GetAwaiter().GetResult(), errTask.GetAwaiter().GetResult());
    }
}
