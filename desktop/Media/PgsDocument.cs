#if NET8_0_OR_GREATER
#nullable disable
#endif

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace SupCraft.Media
{
    public sealed class PgsCue
    {
        public long StartMs { get; set; }
        public long EndMs { get; set; }
        public bool Forced { get; set; }
    }

    public sealed class PgsImage
    {
        public int Width { get; set; }
        public int Height { get; set; }
        public byte[] Bgra { get; set; }
    }

    public sealed class PgsDocument : IDisposable
    {
        private const int MaxRows = 30000;
        private const int MaxObjects = 4096;
        private const long MaxObjectPixels = 8L * 1024L * 1024L;
        private const long MaxRenderPixels = 8L * 1024L * 1024L;
        private const long MaxTotalRleBytes = 512L * 1024L * 1024L;
        private const int MaxTotalFragments = 600000;
        private const long MaxTotalPlacements = 1000000L;
        private const long PtsWrap = 4294967296L;
        private const int WindowBytes = 2 * 1024 * 1024;

        private readonly object _sync;
        private FileStream _stream;
        private readonly long _fileLength;
        private readonly int _width;
        private readonly int _height;
        private readonly Row[] _rows;
        private bool _disposed;

        private PgsDocument(FileStream stream, long fileLength, int width, int height, List<Row> rows)
        {
            _sync = new object();
            _stream = stream;
            _fileLength = fileLength;
            _width = width;
            _height = height;
            _rows = rows.ToArray();
        }

        public int Width
        {
            get { return _width; }
        }

        public int Height
        {
            get { return _height; }
        }

        public int Count
        {
            get { return _rows.Length; }
        }

        public static PgsDocument Open(string path, CancellationToken token)
        {
            if (path == null) throw new ArgumentNullException("path");
            if (path.Length == 0) throw new ArgumentException("PGS 文件路径不能为空", "path");
            token.ThrowIfCancellationRequested();

            FileStream stream = null;
            try
            {
                stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.SequentialScan);
                long length = stream.Length;
                if (length == 0) throw Bad("PGS 文件为空");

                Parser parser = new Parser(stream, length, token);
                parser.Parse();

                PgsDocument document = new PgsDocument(stream, length, parser.VideoWidth, parser.VideoHeight, parser.Rows);
                stream = null;
                return document;
            }
            finally
            {
                if (stream != null) stream.Dispose();
            }
        }

        public PgsCue GetCue(int index)
        {
            lock (_sync)
            {
                ThrowIfDisposed();
                if (index < 0 || index >= _rows.Length) throw InvalidIndex(index);
                Row row = _rows[index];
                PgsCue cue = new PgsCue();
                cue.StartMs = row.StartMs;
                cue.EndMs = row.EndMs;
                cue.Forced = row.Composition.Forced;
                return cue;
            }
        }

        public PgsImage Render(int index, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            lock (_sync)
            {
                ThrowIfDisposed();
                if (index < 0 || index >= _rows.Length) throw InvalidIndex(index);
                token.ThrowIfCancellationRequested();

                Row row = _rows[index];
                int width = row.Composition.Width;
                int height = row.Composition.Height;
                byte[] output = new byte[checked(width * height * 4)];

                byte[] paletteB = new byte[256];
                byte[] paletteG = new byte[256];
                byte[] paletteR = new byte[256];
                byte[] paletteA = new byte[256];
                BuildPalette(row.Palette, paletteB, paletteG, paletteR, paletteA);

                byte[] rleBuffer = new byte[65536];
                Placement[] placements = row.Composition.Placements;
                for (int i = 0; i < placements.Length; i++)
                {
                    token.ThrowIfCancellationRequested();
                    Placement placement = placements[i];
                    RleReader reader = new RleReader(_stream, _fileLength, placement.Object, rleBuffer, token);
                    DecodePlacement(placement, output, width, paletteB, paletteG, paletteR, paletteA, reader, token);
                    reader.Drain();
                }
                token.ThrowIfCancellationRequested();

                PgsImage image = new PgsImage();
                image.Width = width;
                image.Height = height;
                image.Bgra = output;
                return image;
            }
        }

        public void Dispose()
        {
            lock (_sync)
            {
                if (_disposed) return;
                _disposed = true;
                if (_stream != null)
                {
                    _stream.Dispose();
                    _stream = null;
                }
            }
        }

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException("PgsDocument");
        }

        private static ArgumentOutOfRangeException InvalidIndex(int index)
        {
            return new ArgumentOutOfRangeException("index", "字幕索引无效：" + index);
        }

        private static InvalidDataException Bad(string message)
        {
            return new InvalidDataException(message);
        }

        private static double JsRound(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value == 0.0) return value;
            if (value >= 4503599627370496.0 || value <= -4503599627370496.0) return value;
            double floor = Math.Floor(value);
            double fraction = value - floor;
            if (fraction >= 0.5) return floor + 1.0;
            return floor;
        }

        private static long PtsToMs(long extended)
        {
            double ms = JsRound((double)extended / 90.0);
            if (double.IsNaN(ms) || double.IsInfinity(ms) || ms < -9223372036854775808.0 || ms >= 9223372036854775808.0)
            {
                throw Bad("PTS 时间戳超出有效范围");
            }
            return (long)ms;
        }

        private static int RoundByte(double value)
        {
            double rounded = JsRound(value);
            if (rounded <= 0.0) return 0;
            if (rounded >= 255.0) return 255;
            return (int)rounded;
        }

        private static void BuildPalette(Palette palette, byte[] paletteB, byte[] paletteG, byte[] paletteR, byte[] paletteA)
        {
            byte[] present = palette.Present;
            byte[] data = palette.Data;
            for (int i = 0; i < 256; i++)
            {
                if (present[i] == 0) continue;
                int offset = i * 4;
                int alpha = data[offset + 3];
                if (alpha == 0) continue;

                int y = data[offset];
                int cr = data[offset + 1] - 128;
                int cb = data[offset + 2] - 128;
                double luma = 1.1643835616 * (y - 16);
                paletteR[i] = (byte)RoundByte(luma + 1.7927410714 * cr);
                paletteG[i] = (byte)RoundByte(luma - 0.2132486142 * cb - 0.5329093286 * cr);
                paletteB[i] = (byte)RoundByte(luma + 2.1124020441 * cb);
                paletteA[i] = (byte)alpha;
            }
        }

        private static void BlendPixel(byte[] output, int offset, byte[] paletteB, byte[] paletteG, byte[] paletteR, byte[] paletteA, int color)
        {
            int sourceA = paletteA[color];
            if (sourceA == 0) return;

            int sourceR = paletteR[color];
            int sourceG = paletteG[color];
            int sourceB = paletteB[color];
            int destA = output[offset + 3];

            if (destA == 0 || sourceA == 255)
            {
                output[offset] = (byte)sourceB;
                output[offset + 1] = (byte)sourceG;
                output[offset + 2] = (byte)sourceR;
                output[offset + 3] = (byte)sourceA;
                return;
            }

            if (destA == 255)
            {
                int inverse = 255 - sourceA;
                output[offset] = (byte)RoundByte((sourceB * sourceA + output[offset] * inverse) / 255.0);
                output[offset + 1] = (byte)RoundByte((sourceG * sourceA + output[offset + 1] * inverse) / 255.0);
                output[offset + 2] = (byte)RoundByte((sourceR * sourceA + output[offset + 2] * inverse) / 255.0);
                output[offset + 3] = 255;
                return;
            }

            double srcA = sourceA / 255.0;
            double dstA = destA / 255.0;
            double outA = srcA + dstA * (1.0 - srcA);
            if (outA <= 0.0) return;

            double srcWeight = srcA / outA;
            double dstWeight = (dstA * (1.0 - srcA)) / outA;
            output[offset] = (byte)RoundByte(sourceB * srcWeight + output[offset] * dstWeight);
            output[offset + 1] = (byte)RoundByte(sourceG * srcWeight + output[offset + 1] * dstWeight);
            output[offset + 2] = (byte)RoundByte(sourceR * srcWeight + output[offset + 2] * dstWeight);
            output[offset + 3] = (byte)RoundByte(outA * 255.0);
        }

        private static void DecodePlacement(Placement placement, byte[] output, int outWidth, byte[] paletteB, byte[] paletteG, byte[] paletteR, byte[] paletteA, RleReader reader, CancellationToken token)
        {
            ObjectDef obj = placement.Object;
            int objectWidth = obj.Width;
            int objectHeight = obj.Height;
            int sx0 = placement.Sx;
            int sy0 = placement.Sy;
            int sx1 = sx0 + placement.Sw;
            int sy1 = sy0 + placement.Sh;
            int x = 0;
            int y = 0;
            int steps = 0;

            while (reader.Remaining > 0 && y < objectHeight)
            {
                steps++;
                if ((steps & 0x3FFF) == 0) token.ThrowIfCancellationRequested();

                int code = reader.ReadByte();
                if (code != 0)
                {
                    if (x >= objectWidth) throw Bad("RLE 数据损坏：行内像素超出对象宽度");
                    if (y >= sy0 && y < sy1 && x >= sx0 && x < sx1)
                    {
                        int offset = ((placement.Dy + (y - sy0)) * outWidth + placement.Dx + (x - sx0)) * 4;
                        BlendPixel(output, offset, paletteB, paletteG, paletteR, paletteA, code);
                    }
                    x++;
                    continue;
                }

                if (reader.Remaining <= 0) throw Bad("RLE 数据损坏：转义码后缺少控制字节");
                int flags = reader.ReadByte();
                if (flags == 0)
                {
                    x = 0;
                    y++;
                    continue;
                }

                int runLength = flags & 0x3F;
                if ((flags & 0x40) != 0)
                {
                    if (reader.Remaining <= 0) throw Bad("RLE 数据损坏：长游程缺少长度字节");
                    runLength = (runLength << 8) | reader.ReadByte();
                }
                int color = 0;
                if ((flags & 0x80) != 0)
                {
                    if (reader.Remaining <= 0) throw Bad("RLE 数据损坏：长游程缺少颜色字节");
                    color = reader.ReadByte();
                }
                if (runLength == 0) continue;
                if (x + runLength > objectWidth) throw Bad("RLE 数据损坏：游程超出对象行宽");

                if (y >= sy0 && y < sy1 && paletteA[color] != 0)
                {
                    int from = Math.Max(x, sx0);
                    int to = Math.Min(x + runLength, sx1);
                    if (from < to)
                    {
                        int destY = placement.Dy + (y - sy0);
                        int start = from - sx0;
                        int end = to - sx0;
                        for (int px = start; px < end; px++)
                        {
                            int offset = (destY * outWidth + placement.Dx + px) * 4;
                            BlendPixel(output, offset, paletteB, paletteG, paletteR, paletteA, color);
                        }
                    }
                }
                x += runLength;
            }
        }

        private static int U16(byte[] bytes, int offset)
        {
            return (bytes[offset] << 8) | bytes[offset + 1];
        }

        private static int U24(byte[] bytes, int offset)
        {
            return (bytes[offset] << 16) | (bytes[offset + 1] << 8) | bytes[offset + 2];
        }

        private static long U32(byte[] bytes, int offset)
        {
            return ((long)bytes[offset] << 24) | ((long)bytes[offset + 1] << 16) | ((long)bytes[offset + 2] << 8) | (long)bytes[offset + 3];
        }

        private sealed class Parser
        {
            private readonly FileStream _stream;
            private readonly long _fileLength;
            private readonly CancellationToken _token;
            private readonly byte[] _buffer;
            private long _windowStart;
            private int _windowCount;

            private readonly List<Row> _rows;
            private Row _activeRow;
            private readonly Dictionary<int, ObjectDef> _objects;
            private readonly Dictionary<int, Palette> _palettes;
            private readonly Dictionary<int, WindowDef> _windows;
            private readonly Dictionary<int, PendingOds> _pendingOds;
            private long _totalRleBytes;
            private int _totalFragments;
            private long _totalPlacements;
            private long _lastRawPts;
            private bool _hasLastRawPts;
            private long _wrapOffset;
            private long _lastDisplayMs;
            private Composition _lastComposition;
            private PendingPcs _pcs;
            private bool _sawPcs;

            public int VideoWidth;
            public int VideoHeight;
            public List<Row> Rows;

            public Parser(FileStream stream, long fileLength, CancellationToken token)
            {
                _stream = stream;
                _fileLength = fileLength;
                _token = token;
                int bufferSize = (int)Math.Min((long)WindowBytes, fileLength);
                if (bufferSize < 1) bufferSize = 1;
                _buffer = new byte[bufferSize];
                _rows = new List<Row>();
                _objects = new Dictionary<int, ObjectDef>();
                _palettes = new Dictionary<int, Palette>();
                _windows = new Dictionary<int, WindowDef>();
                _pendingOds = new Dictionary<int, PendingOds>();
                VideoWidth = 0;
                VideoHeight = 0;
                Rows = _rows;
            }

            public void Parse()
            {
                long offset = 0;
                while (offset < _fileLength)
                {
                    _token.ThrowIfCancellationRequested();
                    if (_fileLength - offset < 13) throw Bad("PGS 文件被截断：段头不完整");
                    LoadWindow(offset, 13);
                    int head = (int)(offset - _windowStart);
                    if (_buffer[head] != 0x50 || _buffer[head + 1] != 0x47)
                    {
                        throw Bad("无效的 PGS 文件：缺少 PG 段标识");
                    }
                    long pts = U32(_buffer, head + 2);
                    int type = _buffer[head + 10];
                    int size = U16(_buffer, head + 11);
                    long payloadStart = offset + 13;
                    if ((long)size > _fileLength - payloadStart)
                    {
                        throw Bad("PGS 文件被截断：0x" + type.ToString("X") + " 段数据不完整");
                    }

                    int payloadIndex = 0;
                    if (size > 0)
                    {
                        LoadWindow(payloadStart, size);
                        payloadIndex = (int)(payloadStart - _windowStart);
                    }

                    if (type == 0x16)
                    {
                        HandlePcs(pts, _buffer, payloadIndex, size);
                    }
                    else if (type == 0x17)
                    {
                        HandleWds(_buffer, payloadIndex, size);
                    }
                    else if (type == 0x14)
                    {
                        HandlePds(_buffer, payloadIndex, size);
                    }
                    else if (type == 0x15)
                    {
                        HandleOds(_buffer, payloadIndex, size, payloadStart);
                    }
                    else if (type == 0x80)
                    {
                        HandleEnd();
                    }
                    else
                    {
                        throw Bad("无效的 PGS 文件：未知段类型 0x" + type.ToString("X"));
                    }

                    offset = payloadStart + size;
                }
                _token.ThrowIfCancellationRequested();
                FinalizeParse();
            }

            private void LoadWindow(long offset, int length)
            {
                if (length <= 0) return;
                if (offset < 0 || offset > _fileLength || (long)length > _fileLength - offset)
                {
                    throw Bad("PGS 文件被截断");
                }
                if (_windowCount > 0 && offset >= _windowStart && offset + length <= _windowStart + (long)_windowCount) return;

                int want = (int)Math.Min((long)_buffer.Length, _fileLength - offset);
                if (want < length) throw Bad("PGS 文件被截断");
                _token.ThrowIfCancellationRequested();
                _stream.Seek(offset, SeekOrigin.Begin);
                int got = 0;
                while (got < want)
                {
                    int read = _stream.Read(_buffer, got, want - got);
                    if (read <= 0) throw Bad("PGS 文件被截断");
                    got += read;
                }
                _windowStart = offset;
                _windowCount = got;
            }

            private long UnwrapPts(long raw)
            {
                if (!_hasLastRawPts)
                {
                    _hasLastRawPts = true;
                    _lastRawPts = raw;
                    return raw;
                }
                long diff = raw - _lastRawPts;
                try
                {
                    if (diff < -2147483648L) _wrapOffset = checked(_wrapOffset + PtsWrap);
                    else if (diff > 2147483648L) _wrapOffset = checked(_wrapOffset - PtsWrap);
                    _lastRawPts = raw;
                    return checked(raw + _wrapOffset);
                }
                catch (OverflowException)
                {
                    throw Bad("PTS 时间戳超出有效范围");
                }
            }

            private void HandlePcs(long pts, byte[] bytes, int offset, int length)
            {
                if (_pcs != null) throw Bad("PGS 数据损坏：上一个显示集缺少 END 段");
                if (length < 11) throw Bad("PCS 段损坏：数据长度不足 11 字节");

                int videoWidth = U16(bytes, offset);
                int videoHeight = U16(bytes, offset + 2);
                int state = bytes[offset + 7];
                int paletteUpdateFlag = bytes[offset + 8];
                int paletteId = bytes[offset + 9];
                int count = bytes[offset + 10];

                if (state != 0x00 && state != 0x40 && state != 0x80)
                {
                    throw Bad("PCS 段损坏：未知的组合状态 0x" + state.ToString("X"));
                }
                if (state == 0x80)
                {
                    _objects.Clear();
                    _windows.Clear();
                    _palettes.Clear();
                    _pendingOds.Clear();
                    _lastComposition = null;
                }

                int pos = 11;
                CompositionObject[] objects = new CompositionObject[count];
                for (int i = 0; i < count; i++)
                {
                    if (pos + 8 > length) throw Bad("PCS 段损坏：组合对象数据不完整");
                    CompositionObject item = new CompositionObject();
                    item.ObjectId = U16(bytes, offset + pos);
                    item.WindowId = bytes[offset + pos + 2];
                    item.Flags = bytes[offset + pos + 3];
                    item.X = U16(bytes, offset + pos + 4);
                    item.Y = U16(bytes, offset + pos + 6);
                    pos += 8;
                    if ((item.Flags & 0x80) != 0)
                    {
                        if (pos + 8 > length) throw Bad("PCS 段损坏：对象裁剪数据不完整");
                        item.HasCrop = true;
                        item.CropX = U16(bytes, offset + pos);
                        item.CropY = U16(bytes, offset + pos + 2);
                        item.CropWidth = U16(bytes, offset + pos + 4);
                        item.CropHeight = U16(bytes, offset + pos + 6);
                        pos += 8;
                    }
                    objects[i] = item;
                }
                if (pos != length) throw Bad("PCS 段损坏：数据长度与对象数量不匹配");

                long extended = UnwrapPts(pts);
                _sawPcs = true;
                VideoWidth = videoWidth;
                VideoHeight = videoHeight;
                PendingPcs pcs = new PendingPcs();
                pcs.StartMs = PtsToMs(extended);
                pcs.PaletteUpdateFlag = paletteUpdateFlag;
                pcs.PaletteId = paletteId;
                pcs.Objects = objects;
                _pcs = pcs;
            }

            private void HandleWds(byte[] bytes, int offset, int length)
            {
                if (length < 1) throw Bad("WDS 段损坏：数据长度不足");
                int count = bytes[offset];
                if (length != 1 + count * 9) throw Bad("WDS 段损坏：窗口数据长度与数量不匹配");
                int pos = 1;
                for (int i = 0; i < count; i++)
                {
                    int id = bytes[offset + pos];
                    int x = U16(bytes, offset + pos + 1);
                    int y = U16(bytes, offset + pos + 3);
                    int width = U16(bytes, offset + pos + 5);
                    int height = U16(bytes, offset + pos + 7);
                    if (width == 0 || height == 0) throw Bad("WDS 段损坏：窗口尺寸为零");
                    WindowDef window = new WindowDef();
                    window.X = x;
                    window.Y = y;
                    window.Width = width;
                    window.Height = height;
                    _windows[id] = window;
                    pos += 9;
                }
            }

            private void HandlePds(byte[] bytes, int offset, int length)
            {
                if (length < 2) throw Bad("PDS 段损坏：数据长度不足 2 字节");
                if ((length - 2) % 5 != 0) throw Bad("PDS 段损坏：调色板项数据不完整");
                int paletteId = bytes[offset];
                Palette palette = new Palette();
                int pos = 2;
                while (pos < length)
                {
                    int entry = bytes[offset + pos];
                    palette.Present[entry] = 1;
                    int target = entry * 4;
                    palette.Data[target] = bytes[offset + pos + 1];
                    palette.Data[target + 1] = bytes[offset + pos + 2];
                    palette.Data[target + 2] = bytes[offset + pos + 3];
                    palette.Data[target + 3] = bytes[offset + pos + 4];
                    pos += 5;
                }
                _palettes[paletteId] = palette;
            }

            private void HandleOds(byte[] bytes, int offset, int length, long payloadOffset)
            {
                if (length < 4) throw Bad("ODS 段损坏：数据长度不足 4 字节");
                int objectId = U16(bytes, offset);
                int flags = bytes[offset + 3];
                bool first = (flags & 0x80) != 0;
                bool last = (flags & 0x40) != 0;

                if (first)
                {
                    if (_pendingOds.ContainsKey(objectId)) throw Bad("ODS 段损坏：对象尚未结束就出现新的首片");
                    if (length < 11) throw Bad("ODS 段损坏：首片数据长度不足 11 字节");
                    int declared = U24(bytes, offset + 4);
                    int width = U16(bytes, offset + 7);
                    int height = U16(bytes, offset + 9);
                    if (declared < 4) throw Bad("ODS 段损坏：对象数据长度无效");
                    if (width == 0 || height == 0) throw Bad("ODS 段损坏：对象尺寸为零");
                    long pixels = (long)width * (long)height;
                    if (pixels > MaxObjectPixels)
                    {
                        throw Bad("ODS 对象过大：超过 " + MaxObjectPixels + " 像素内存上限");
                    }

                    int rleLength = declared - 4;
                    int firstLength = length - 11;
                    if (firstLength > rleLength) throw Bad("ODS 段损坏：对象数据超出声明长度");
                    AccountRleBytes(firstLength);
                    AccountFragment();

                    PendingOds record = new PendingOds();
                    record.Id = objectId;
                    record.Width = width;
                    record.Height = height;
                    record.RleLength = rleLength;
                    record.Fragments = new List<Fragment>();
                    record.Received = firstLength;
                    if (firstLength > 0) record.Fragments.Add(new Fragment(payloadOffset + 11, firstLength));
                    if (last) FinishOds(record);
                    else _pendingOds.Add(objectId, record);
                }
                else
                {
                    PendingOds record;
                    if (!_pendingOds.TryGetValue(objectId, out record)) throw Bad("ODS 段损坏：续片缺少对应的首片");
                    int nextLength = length - 4;
                    if (record.Received + nextLength > record.RleLength) throw Bad("ODS 段损坏：对象数据超出声明长度");
                    AccountRleBytes(nextLength);
                    AccountFragment();
                    if (nextLength > 0) record.Fragments.Add(new Fragment(payloadOffset + 4, nextLength));
                    record.Received += nextLength;
                    if (last)
                    {
                        _pendingOds.Remove(objectId);
                        FinishOds(record);
                    }
                }
            }

            private void AccountRleBytes(int count)
            {
                if (count <= 0) return;
                if (count > MaxTotalRleBytes - _totalRleBytes)
                {
                    throw Bad("PGS 内存占用超过上限：RLE 数据总量超过 " + MaxTotalRleBytes + " 字节");
                }
                _totalRleBytes += count;
            }

            private void AccountFragment()
            {
                if (_totalFragments >= MaxTotalFragments)
                {
                    throw Bad("PGS 内存占用超过上限：ODS 分段总数超过 " + MaxTotalFragments);
                }
                _totalFragments++;
            }

            private void FinishOds(PendingOds record)
            {
                if (record.Received != record.RleLength) throw Bad("ODS 段损坏：对象数据长度与声明长度不符");
                if (!_objects.ContainsKey(record.Id) && _objects.Count >= MaxObjects)
                {
                    throw Bad("PGS 对象数量超过上限（" + MaxObjects + "）");
                }
                ObjectDef obj = new ObjectDef();
                obj.Id = record.Id;
                obj.Width = record.Width;
                obj.Height = record.Height;
                obj.RleLength = record.RleLength;
                obj.Fragments = record.Fragments.Count == 0 ? new Fragment[0] : record.Fragments.ToArray();
                _objects[record.Id] = obj;
            }

            private void HandleEnd()
            {
                if (_pcs == null) throw Bad("PGS 数据损坏：END 段之前缺少 PCS 段");
                if (_pendingOds.Count != 0) throw Bad("PGS 文件被截断：ODS 对象数据不完整");
                CommitDisplaySet(_pcs);
                _pcs = null;
            }

            private void CommitDisplaySet(PendingPcs pcs)
            {
                if (_activeRow != null)
                {
                    _activeRow.EndMs = Math.Max(_activeRow.StartMs, pcs.StartMs);
                    _activeRow = null;
                }
                _lastDisplayMs = pcs.StartMs;

                Palette palette;
                _palettes.TryGetValue(pcs.PaletteId, out palette);

                if (pcs.Objects.Length == 0)
                {
                    if (pcs.PaletteUpdateFlag != 0 && _lastComposition != null)
                    {
                        if (palette == null) throw Bad("PCS 段引用了未定义的调色板 " + pcs.PaletteId);
                        AddRow(pcs.StartMs, _lastComposition, palette);
                        return;
                    }
                    _lastComposition = null;
                    return;
                }

                if (palette == null) throw Bad("PCS 段引用了未定义的调色板 " + pcs.PaletteId);

                bool forced = false;
                List<Placement> placements = new List<Placement>();
                int minX = int.MaxValue;
                int minY = int.MaxValue;
                int maxX = int.MinValue;
                int maxY = int.MinValue;

                for (int i = 0; i < pcs.Objects.Length; i++)
                {
                    CompositionObject item = pcs.Objects[i];
                    if ((item.Flags & 0x40) != 0) forced = true;

                    WindowDef window;
                    if (!_windows.TryGetValue(item.WindowId, out window))
                    {
                        throw Bad("PCS 段引用了未定义的窗口 " + item.WindowId);
                    }
                    ObjectDef obj;
                    if (!_objects.TryGetValue(item.ObjectId, out obj))
                    {
                        throw Bad("PCS 段引用了未定义的对象 " + item.ObjectId);
                    }

                    int srcX = 0;
                    int srcY = 0;
                    int drawWidth = obj.Width;
                    int drawHeight = obj.Height;
                    if (item.HasCrop)
                    {
                        srcX = item.CropX;
                        srcY = item.CropY;
                        drawWidth = item.CropWidth;
                        drawHeight = item.CropHeight;
                        if (srcX + drawWidth > obj.Width || srcY + drawHeight > obj.Height)
                        {
                            throw Bad("PCS 段损坏：对象 " + obj.Id + " 的裁剪区域超出对象范围");
                        }
                    }
                    if (drawWidth == 0 || drawHeight == 0) continue;

                    int left = item.X + srcX;
                    int top = item.Y + srcY;
                    int right = left + drawWidth;
                    int bottom = top + drawHeight;
                    int windowRight = window.X + window.Width;
                    int windowBottom = window.Y + window.Height;
                    int clipLeft = Math.Max(left, window.X);
                    int clipTop = Math.Max(top, window.Y);
                    int clipRight = Math.Min(right, windowRight);
                    int clipBottom = Math.Min(bottom, windowBottom);
                    if (clipRight <= clipLeft || clipBottom <= clipTop) continue;

                    int dxSource = clipLeft - left;
                    int dySource = clipTop - top;
                    Placement placement = new Placement();
                    placement.Object = obj;
                    placement.Sx = srcX + dxSource;
                    placement.Sy = srcY + dySource;
                    placement.Sw = clipRight - clipLeft;
                    placement.Sh = clipBottom - clipTop;
                    placement.Dx = clipLeft;
                    placement.Dy = clipTop;
                    placements.Add(placement);

                    if (clipLeft < minX) minX = clipLeft;
                    if (clipTop < minY) minY = clipTop;
                    if (clipRight > maxX) maxX = clipRight;
                    if (clipBottom > maxY) maxY = clipBottom;
                }

                if (placements.Count == 0)
                {
                    _lastComposition = null;
                    return;
                }

                int width = maxX - minX;
                int height = maxY - minY;
                long outputPixels = (long)width * (long)height;
                if (outputPixels > MaxRenderPixels)
                {
                    throw Bad("字幕渲染尺寸过大：超过 " + MaxRenderPixels + " 像素内存上限");
                }

                for (int i = 0; i < placements.Count; i++)
                {
                    placements[i].Dx -= minX;
                    placements[i].Dy -= minY;
                }

                Composition composition = new Composition();
                composition.Width = width;
                composition.Height = height;
                composition.Forced = forced;
                composition.Placements = placements.ToArray();
                _lastComposition = composition;
                AddRow(pcs.StartMs, _lastComposition, palette);
            }

            private void AddRow(long startMs, Composition composition, Palette palette)
            {
                if (_rows.Count >= MaxRows) throw Bad("字幕条目数超过上限（" + MaxRows + "）");
                _totalPlacements += composition.Placements.Length;
                if (_totalPlacements > MaxTotalPlacements) throw Bad("PGS 对象布局数量超过内存上限");
                Row row = new Row();
                row.StartMs = startMs;
                row.Composition = composition;
                row.Palette = palette;
                _rows.Add(row);
                _activeRow = row;
            }

            private void FinalizeParse()
            {
                if (_pendingOds.Count != 0) throw Bad("PGS 文件被截断：ODS 对象数据不完整");
                if (_pcs != null) throw Bad("PGS 文件被截断：显示集缺少 END 段");
                if (!_sawPcs) throw Bad("无效的 PGS 文件：未找到 PCS 段");

                if (_activeRow != null)
                {
                    if (_lastDisplayMs > _activeRow.StartMs)
                    {
                        _activeRow.EndMs = _lastDisplayMs;
                    }
                    else
                    {
                        if (_activeRow.StartMs == long.MaxValue) throw Bad("PTS 时间戳超出有效范围");
                        _activeRow.EndMs = _activeRow.StartMs + 1;
                    }
                    _activeRow = null;
                }
            }
        }

        private sealed class RleReader
        {
            private readonly FileStream _stream;
            private readonly long _fileLength;
            private readonly Fragment[] _fragments;
            private readonly byte[] _buffer;
            private readonly CancellationToken _token;
            private int _fragmentIndex;
            private int _bufferPos;
            private int _bufferCount;
            private int _remaining;

            public RleReader(FileStream stream, long fileLength, ObjectDef obj, byte[] buffer, CancellationToken token)
            {
                _stream = stream;
                _fileLength = fileLength;
                _fragments = obj.Fragments;
                _buffer = buffer;
                _token = token;
                _remaining = obj.RleLength;
            }

            public int Remaining
            {
                get { return _remaining; }
            }

            public byte ReadByte()
            {
                if (_remaining <= 0) throw Bad("PGS 文件被截断：ODS 对象数据不完整");
                if (_bufferPos >= _bufferCount) LoadNextFragment();
                byte value = _buffer[_bufferPos++];
                _remaining--;
                return value;
            }

            private void LoadNextFragment()
            {
                while (_fragmentIndex < _fragments.Length)
                {
                    Fragment fragment = _fragments[_fragmentIndex++];
                    if (fragment.Length <= 0) continue;
                    _token.ThrowIfCancellationRequested();
                    if (fragment.Length > _buffer.Length || fragment.Offset < 0 || fragment.Length > _fileLength || fragment.Offset > _fileLength - fragment.Length)
                    {
                        throw Bad("PGS 文件被截断：ODS 对象数据不完整");
                    }
                    _stream.Seek(fragment.Offset, SeekOrigin.Begin);
                    int got = 0;
                    while (got < fragment.Length)
                    {
                        int read = _stream.Read(_buffer, got, fragment.Length - got);
                        if (read <= 0) throw Bad("PGS 文件被截断：ODS 对象数据不完整");
                        got += read;
                    }
                    _bufferPos = 0;
                    _bufferCount = got;
                    return;
                }
                throw Bad("PGS 文件被截断：ODS 对象数据不完整");
            }

            public void Drain()
            {
                _remaining = 0;
                _bufferPos = 0;
                _bufferCount = 0;
                _fragmentIndex = _fragments.Length;
            }
        }

        private sealed class Palette
        {
            public readonly byte[] Present;
            public readonly byte[] Data;

            public Palette()
            {
                Present = new byte[256];
                Data = new byte[256 * 4];
            }
        }

        private sealed class Fragment
        {
            public long Offset;
            public int Length;

            public Fragment(long offset, int length)
            {
                Offset = offset;
                Length = length;
            }
        }

        private sealed class ObjectDef
        {
            public int Id;
            public int Width;
            public int Height;
            public int RleLength;
            public Fragment[] Fragments;
        }

        private sealed class WindowDef
        {
            public int X;
            public int Y;
            public int Width;
            public int Height;
        }

        private sealed class CompositionObject
        {
            public int ObjectId;
            public int WindowId;
            public int Flags;
            public int X;
            public int Y;
            public bool HasCrop;
            public int CropX;
            public int CropY;
            public int CropWidth;
            public int CropHeight;
        }

        private sealed class Placement
        {
            public ObjectDef Object;
            public int Sx;
            public int Sy;
            public int Sw;
            public int Sh;
            public int Dx;
            public int Dy;
        }

        private sealed class Composition
        {
            public int Width;
            public int Height;
            public bool Forced;
            public Placement[] Placements;
        }

        private sealed class Row
        {
            public long StartMs;
            public long EndMs;
            public Composition Composition;
            public Palette Palette;
        }

        private sealed class PendingPcs
        {
            public long StartMs;
            public int PaletteUpdateFlag;
            public int PaletteId;
            public CompositionObject[] Objects;
        }

        private sealed class PendingOds
        {
            public int Id;
            public int Width;
            public int Height;
            public int RleLength;
            public int Received;
            public List<Fragment> Fragments;
        }
    }
}
