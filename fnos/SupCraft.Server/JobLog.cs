using System.Text;

namespace SupCraft.Server;

public sealed class JobLog
{
    const int MaxBytes = 1024 * 1024;
    const int MaxLineChars = 4000;
    const int ReadChunkBytes = 8192;
    static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false);
    readonly AppPaths paths;
    readonly object gate = new();

    public JobLog(AppPaths paths) => this.paths = paths;

    public string FileFor(string id) => Path.Combine(paths.LogDirectory, id + ".log");

    public void Write(string id, string line)
    {
        line ??= "";
        if (line.Length > MaxLineChars) line = line[..MaxLineChars] + "…";
        string entry = DateTime.Now.ToString("HH:mm:ss") + " " + line + Environment.NewLine;
        byte[] bytes = Utf8.GetBytes(entry);
        lock (gate)
        {
            try
            {
                Directory.CreateDirectory(paths.LogDirectory);
                string path = FileFor(id);
                using var stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
                if (stream.Length + bytes.Length > MaxBytes)
                {
                    byte[] tail = ReadTailBytes(stream, MaxBytes / 2);
                    stream.SetLength(0);
                    stream.Position = 0;
                    stream.Write(tail, 0, tail.Length);
                    stream.Write(bytes, 0, bytes.Length);
                }
                else
                {
                    stream.Seek(0, SeekOrigin.End);
                    stream.Write(bytes, 0, bytes.Length);
                }
                stream.Flush();
            }
            catch (Exception)
            {
                // Logging must never interrupt conversion or request handling.
            }
        }
    }

    static byte[] ReadTailBytes(FileStream stream, int maxBytes)
    {
        long keep = Math.Min(stream.Length, Math.Max(0, maxBytes));
        if (keep <= 0) return [];
        long start = stream.Length - keep;
        var buffer = new byte[keep];
        stream.Position = start;
        int read = 0;
        while (read < buffer.Length)
        {
            int count = stream.Read(buffer, read, buffer.Length - read);
            if (count <= 0) break;
            read += count;
        }
        if (read != buffer.Length) Array.Resize(ref buffer, read);
        if (start > 0 && read > 0)
        {
            int newline = Array.IndexOf(buffer, (byte)'\n', 0, read);
            if (newline >= 0)
            {
                int offset = newline + 1;
                if (offset >= read) return [];
                return buffer[offset..read];
            }
        }
        return buffer;
    }

    public int DeleteJobs(IReadOnlyList<string> ids)
    {
        if (ids.Count == 0) return 0;
        lock (gate)
        {
            string directory;
            try
            {
                directory = Path.GetFullPath(paths.LogDirectory);
                if (!Directory.Exists(directory)) return 0;
                var info = new DirectoryInfo(directory);
                if (info.LinkTarget != null || (info.Attributes & FileAttributes.ReparsePoint) != 0) return ids.Count;
            }
            catch (Exception)
            {
                return ids.Count;
            }
            string prefix = directory.EndsWith(Path.DirectorySeparatorChar) ? directory : directory + Path.DirectorySeparatorChar;
            int failures = 0;
            foreach (string id in ids)
            {
                if (!IsJobId(id))
                {
                    failures++;
                    continue;
                }
                string path = Path.GetFullPath(Path.Combine(directory, id + ".log"));
                if (!path.StartsWith(prefix, AppPaths.PathComparison))
                {
                    failures++;
                    continue;
                }
                try
                {
                    if (!File.Exists(path)) continue;
                    if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                    {
                        failures++;
                        continue;
                    }
                    File.Delete(path);
                }
                catch (Exception)
                {
                    failures++;
                }
            }
            return failures;
        }
    }

    static bool IsJobId(string id)
    {
        if (id == null || id.Length != 36 || !id.StartsWith("job_", StringComparison.Ordinal)) return false;
        for (int i = 4; i < id.Length; i++)
        {
            char c = id[i];
            if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'))) return false;
        }
        return true;
    }

    public string ReadTail(string id, int maxLines = 300)
    {
        if (maxLines <= 0) return "";
        string path = FileFor(id);
        lock (gate)
        {
            try
            {
                if (!File.Exists(path)) return "";
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                long length = stream.Length;
                if (length <= 0) return "";

                long startLimit = Math.Max(0, length - MaxBytes);
                long position = length;
                int newlineCount = 0;
                var chunks = new List<byte[]>();
                while (position > startLimit)
                {
                    int size = (int)Math.Min(ReadChunkBytes, position - startLimit);
                    position -= size;
                    var chunk = new byte[size];
                    stream.Position = position;
                    int read = 0;
                    while (read < chunk.Length)
                    {
                        int count = stream.Read(chunk, read, chunk.Length - read);
                        if (count <= 0) break;
                        read += count;
                    }
                    if (read != chunk.Length) Array.Resize(ref chunk, read);
                    chunks.Add(chunk);
                    foreach (byte value in chunk)
                        if (value == (byte)'\n') newlineCount++;
                    if (newlineCount >= maxLines + 1) break;
                }

                int total = chunks.Sum(chunk => chunk.Length);
                var tail = new byte[total];
                int offset = 0;
                for (int i = chunks.Count - 1; i >= 0; i--)
                {
                    Buffer.BlockCopy(chunks[i], 0, tail, offset, chunks[i].Length);
                    offset += chunks[i].Length;
                }

                var lines = Utf8.GetString(tail).Split('\n');
                int begin = position == 0 ? 0 : 1; // Drop a possibly partial first line when the read was truncated.
                int end = lines.Length;
                if (end > begin && lines[end - 1].Length == 0) end--;
                for (int i = begin; i < end; i++) lines[i] = lines[i].TrimEnd('\r');
                if (end - begin > maxLines) begin = end - maxLines;
                if (begin >= end) return "";
                return string.Join(Environment.NewLine, lines, begin, end - begin);
            }
            catch (Exception)
            {
                return "";
            }
        }
    }
}
