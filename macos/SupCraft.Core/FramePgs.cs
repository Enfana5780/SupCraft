// Software playback only. Run one worker per job so cancellation, native
// library failures and thread pool limits stay isolated from the app/server.
using System.Runtime.InteropServices;
using System.Xml;
using SkiaSharp;

namespace SupCraft.Core;

public static class FramePgs
{
    public const string Command = "--supcraft-frame-pgs";
    const string Lib = "SupCraft.Quantizer";

    public static int RunWorker(string[] args)
    {
        if (args.Length != 4 || args[0] != Command || !Path.IsPathFullyQualified(args[1])) return 2;
        try
        {
            // Use the packaged library from toolchain.json, never a system search.
            var library = NativeLibrary.Load(args[1]);
            NativeLibrary.SetDllImportResolver(typeof(FramePgs).Assembly,
                (name, _, _) => name == Lib ? library : IntPtr.Zero);
            ConvertFile(args[2], args[3]);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.GetBaseException().Message);
            return 1;
        }
    }

    [DllImport(Lib)] static extern IntPtr liq_attr_create();
    [DllImport(Lib)] static extern void liq_attr_destroy(IntPtr a);
    [DllImport(Lib)] static extern int liq_set_max_colors(IntPtr a, int colors);
    [DllImport(Lib)] static extern int liq_set_speed(IntPtr a, int speed);
    [DllImport(Lib)] static extern int liq_set_quality(IntPtr a, int min, int max);
    [DllImport(Lib)] static extern IntPtr liq_image_create_rgba(IntPtr a, IntPtr pixels, int w, int h, double gamma);
    [DllImport(Lib)] static extern void liq_image_destroy(IntPtr image);
    [DllImport(Lib)] static extern int liq_image_quantize(IntPtr image, IntPtr a, out IntPtr result);
    [DllImport(Lib)] static extern void liq_result_destroy(IntPtr result);
    [DllImport(Lib)] static extern int liq_set_dithering_level(IntPtr result, float value);
    [DllImport(Lib)] static extern int liq_write_remapped_image(IntPtr result, IntPtr image, [Out] byte[] pixels, UIntPtr size);
    [DllImport(Lib)] static extern IntPtr liq_get_palette(IntPtr result);
    static void Check(int status)
    {
        if (status != 0) throw new InvalidDataException("libimagequant error " + status);
    }
    sealed class Frame
    {
        public int X, Y, W, H;
        public long Start, End;
        public bool Forced;
        public required string FileName;
        public byte[] Palette = [], Rle = [];
    }
    static byte Clamp(double v) { return (byte)Math.Max(0, Math.Min(255, Math.Round(v))); }
    static void Quantize(Frame f, IntPtr rgba)
    {
        IntPtr attr = IntPtr.Zero, img = IntPtr.Zero, result = IntPtr.Zero;
        try
        {
            attr = liq_attr_create();
            if (attr == IntPtr.Zero) throw new OutOfMemoryException();
            Check(liq_set_max_colors(attr, 255));
            Check(liq_set_speed(attr, 4));
            Check(liq_set_quality(attr, 0, 100));
            img = liq_image_create_rgba(attr, rgba, f.W, f.H, 0.0);
            if (img == IntPtr.Zero) throw new InvalidDataException("Invalid RGBA image");
            Check(liq_image_quantize(img, attr, out result));
            Check(liq_set_dithering_level(result, 0.95f));
            var indices = new byte[f.W * f.H];
            Check(liq_write_remapped_image(result, img, indices, (UIntPtr)indices.Length));
            IntPtr palette = liq_get_palette(result);
            int count = Marshal.ReadInt32(palette);
            if (count < 1 || count > 255) throw new InvalidDataException("Invalid palette");
            byte[] p = new byte[count * 4]; Marshal.Copy(IntPtr.Add(palette, 4), p, 0, p.Length);
            f.Palette = new byte[2 + 5 * count];
            for (int i = 0; i < count; i++)
            {
                int r = p[4 * i], g = p[4 * i + 1], b = p[4 * i + 2], k = 2 + 5 * i;
                if (p[4 * i + 3] == 0) r = g = b = 0;
                double luma = 0.2126 * r + 0.7152 * g + 0.0722 * b;
                f.Palette[k] = (byte)i;
                f.Palette[k + 1] = Clamp(16 + 219 * luma / 255);
                f.Palette[k + 2] = Clamp(128 + 112 * (r - luma) / (255 * (1 - 0.2126)));
                f.Palette[k + 3] = Clamp(128 + 112 * (b - luma) / (255 * (1 - 0.0722)));
                f.Palette[k + 4] = p[4 * i + 3];
            }
            f.Rle = EncodeRuns(indices, f.W);
        }
        finally
        {
            if (result != IntPtr.Zero) liq_result_destroy(result);
            if (img != IntPtr.Zero) liq_image_destroy(img);
            if (attr != IntPtr.Zero) liq_attr_destroy(attr);
        }
    }
    static byte[] EncodeRuns(byte[] indices, int width)
    {
        using (var stream = new MemoryStream())
        {
            for (int start = 0; start < indices.Length; start += width)
            {
                for (int x = start; x < start + width;)
                {
                    byte c = indices[x]; int end = x + 1;
                    while (end < start + width && indices[end] == c) end++;
                    int n = end - x;
                    if (c != 0 && n <= 2) { stream.WriteByte(c); if (n == 2) stream.WriteByte(c); }
                    else
                    {
                        stream.WriteByte(0);
                        int flags = c == 0 ? 0 : 128;
                        if (n >= 64) stream.WriteByte((byte)(flags | 64 | (n >> 8)));
                        stream.WriteByte((byte)(n >= 64 ? n : flags | n));
                        if (c != 0) stream.WriteByte(c);
                    }
                    x = end;
                }
                stream.WriteByte(0); stream.WriteByte(0);
            }
            return stream.ToArray();
        }
    }
    static void Render(Frame f)
    {
        // Decode directly to straight RGBA; premultiplication would darken
        // partially transparent letters, outlines and fade transitions.
        using var codec = SKCodec.Create(f.FileName) ?? throw new InvalidDataException("Invalid PNG");
        if (codec.Info.Width != f.W || codec.Info.Height != f.H || codec.EncodedFormat != SKEncodedImageFormat.Png)
            throw new InvalidDataException("BDN graphic mismatch");
        using var pixels = new SKBitmap(new SKImageInfo(f.W, f.H, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        if (codec.GetPixels(pixels.Info, pixels.GetPixels()) != SKCodecResult.Success)
            throw new InvalidDataException("Cannot decode BDN graphic");
        Quantize(f, pixels.GetPixels());
    }

    static int width, height, rate, frameCode, sequence;
    static long ticks, lastDecode;
    static long Timestamp(string value)
    {
        int[] t = value.Split(':').Select(int.Parse).ToArray();
        if (t.Length != 4 || t.Any(i => i < 0) || t[1] >= 60 || t[2] >= 60 || t[3] >= rate) throw new InvalidDataException("Invalid timecode");
        long index = ((t[0] * 60L + t[1]) * 60 + t[2]) * rate + t[3];
        return (index * ticks + rate / 2) / rate;
    }
    static Frame ReadFrame(XmlElement e, string root)
    {
        var g = e.SelectSingleNode("Graphic") as XmlElement;
        if (g == null || e.SelectNodes("Graphic")!.Count != 1 || Path.GetFileName(g.InnerText) != g.InnerText)
            throw new InvalidDataException("Expected a single local graphic");
        var f = new Frame
        {
            X = int.Parse(g.GetAttribute("X")),
            Y = int.Parse(g.GetAttribute("Y")),
            W = int.Parse(g.GetAttribute("Width")),
            H = int.Parse(g.GetAttribute("Height")),
            Forced = String.Equals(e.GetAttribute("Forced"), "True", StringComparison.OrdinalIgnoreCase),
            Start = Timestamp(e.GetAttribute("InTC")),
            End = Timestamp(e.GetAttribute("OutTC")),
            FileName = Path.Combine(root, g.InnerText)
        };
        if (f.X < 0 || f.Y < 0 || f.W <= 0 || f.H <= 0 || f.W > width - f.X || f.H > height - f.Y || f.Start >= f.End || f.End > uint.MaxValue)
            throw new InvalidDataException("BDN bounds");
        return f;
    }
    static void Word(Stream s, int n) { s.WriteByte((byte)(n >> 8)); s.WriteByte((byte)n); }
    static void Header(Stream s, long pts, long dts, int kind, int length)
    {
        Word(s, 0x5047);
        Word(s, (int)(pts >> 16)); Word(s, (int)pts);
        Word(s, (int)(dts >> 16)); Word(s, (int)dts);
        s.WriteByte((byte)kind); Word(s, length);
    }
    static void Display(Stream s, Frame f, bool clear)
    {
        long t = clear ? f.End : f.Start;
        long decode = (f.W * f.H * 9L + 1599) / 1600;
        long dts = Math.Max(lastDecode, t - decode - (width * height * 9L + 3199) / 3200);
        lastDecode = Math.Min(t, dts + decode);
        Header(s, t, dts, 0x16, clear ? 11 : 19);
        Word(s, width); Word(s, height); s.WriteByte((byte)frameCode); Word(s, sequence++);
        s.WriteByte((byte)(clear ? 0 : 128)); Word(s, 0); s.WriteByte((byte)(clear ? 0 : 1));
        if (!clear)
        {
            Word(s, 0); s.WriteByte(0); s.WriteByte((byte)(f.Forced ? 64 : 0)); Word(s, f.X); Word(s, f.Y);
        }
        Header(s, Math.Max(dts, t - decode / 2), dts, 0x17, 10);
        Word(s, 0x0100); Word(s, f.X); Word(s, f.Y); Word(s, f.W); Word(s, f.H);
        if (!clear)
        {
            Header(s, dts, dts, 0x14, f.Palette.Length); s.Write(f.Palette, 0, f.Palette.Length);
            int pos = 0;
            while (pos < f.Rle.Length)
            {
                bool first = pos == 0;
                int head = first ? 11 : 4, n = Math.Min(65535 - head, f.Rle.Length - pos);
                Header(s, Math.Min(t, dts + decode), dts, 0x15, n + head);
                Word(s, 0); s.WriteByte(0); s.WriteByte((byte)((first ? 128 : 0) | (pos + n == f.Rle.Length ? 64 : 0)));
                if (first) { int size = f.Rle.Length + 4; s.WriteByte((byte)(size >> 16)); Word(s, size); Word(s, f.W); Word(s, f.H); }
                s.Write(f.Rle, pos, n); pos += n;
            }
        }
        Header(s, lastDecode, lastDecode, 0x80, 0);
    }
    static void ConvertFile(string input, string output)
    {
        var doc = new XmlDocument { XmlResolver = null }; doc.Load(input);
        var format = doc.SelectSingleNode("/BDN/Description/Format") as XmlElement ?? throw new InvalidDataException("Missing BDN format");
        switch (format.GetAttribute("VideoFormat"))
        {
            case "1080p": width = 1920; height = 1080; break;
            case "720p": width = 1280; height = 720; break;
            default: throw new InvalidDataException("Unsupported video format");
        }
        ticks = 90000;
        switch (format.GetAttribute("FrameRate"))
        {
            case "23.976": rate = 24; ticks = 90090; frameCode = 0x10; break;
            case "24": rate = 24; frameCode = 0x20; break;
            case "25": rate = 25; frameCode = 0x30; break;
            case "29.97": rate = 30; ticks = 90090; frameCode = 0x40; break;
            case "50": rate = 50; frameCode = 0x60; break;
            case "59.94": rate = 60; ticks = 90090; frameCode = 0x70; break;
            default: throw new InvalidDataException("Unsupported rate");
        }
        if (!String.Equals(format.GetAttribute("DropFrame"), "False", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Drop frame");
        string root = Path.GetDirectoryName(Path.GetFullPath(input))!;
        var frames = doc.SelectNodes("/BDN/Events/Event")!.Cast<XmlElement>().Select(e => ReadFrame(e, root)).ToArray();
        if (frames.Length is 0 or > 30000) throw new InvalidDataException("Unsupported event count");
        for (int i = 1; i < frames.Length; i++) if (frames[i].Start < frames[i - 1].End) throw new InvalidDataException("Overlapping events");
        var opts = new ParallelOptions { MaxDegreeOfParallelism = Math.Min(8, Math.Max(1, Environment.ProcessorCount / 2)) };

        // Keep working memory bounded on smaller NAS devices.
        int batch = opts.MaxDegreeOfParallelism * 2;
        using (var s = new BufferedStream(new FileStream(output, FileMode.CreateNew, FileAccess.Write, FileShare.None), 131072))
        {
            for (int start = 0; start < frames.Length; start += batch)
            {
                int stop = Math.Min(start + batch, frames.Length);
                Parallel.For(start, stop, opts, i => Render(frames[i]));
                for (int i = start; i < stop; i++)
                {
                    var f = frames[i]; Display(s, f, false);
                    if (i + 1 == frames.Length || frames[i + 1].Start > f.End) Display(s, f, true);
                    f.Palette = []; f.Rle = [];
                }
                if (stop == frames.Length || start / 100 != stop / 100) Console.WriteLine("PGS {0}/{1}", stop, frames.Length);
            }
        }
    }
}
