#if NET8_0_OR_GREATER
#nullable disable
#endif

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace SupCraft.Media
{
    [DataContract]
    public sealed class MuxPair
    {
        [DataMember]
        public string Video { get; set; }

        [DataMember]
        public string Subtitle { get; set; }

        [DataMember]
        public string MatchKind { get; set; }

        public MuxPair()
        {
        }

        public MuxPair(string video, string subtitle, string matchKind)
        {
            Video = video;
            Subtitle = subtitle;
            MatchKind = matchKind;
        }
    }

    public static class DesktopMux
    {
        private const int MaxCaptureChars = 16 * 1024 * 1024;
        private const int MaxLineChars = 64 * 1024;
        private const int MaxDiagnosticChars = 4000;
        private const int MaxFilenameBytes = 255;
        private const int MaxLanguageLength = 35;
        private const string DefaultLanguageCode = "zh-Hans";
        private const string DefaultLanguageName = "简体中文";

        private static readonly bool IsWindows = Path.DirectorySeparatorChar == '\\';

        private static readonly string[] KnownLanguageCodes = new string[]
        {
            "zh-Hans",
            "zh-Hant",
            "zh",
            "yue",
            "en",
            "ja",
            "ko",
            "fr",
            "de",
            "es",
            "it",
            "ru",
            "pt",
            "th",
            "ar",
            "und"
        };

        private static readonly string[] KnownLanguageNames = new string[]
        {
            "简体中文",
            "繁體中文",
            "中文",
            "粤语",
            "英语",
            "日语",
            "韩语",
            "法语",
            "德语",
            "西班牙语",
            "意大利语",
            "俄语",
            "葡萄牙语",
            "泰语",
            "阿拉伯语",
            "未指定"
        };

        private static readonly Regex SeasonEpisodeRegex = new Regex(@"s(\d+)[\s._-]*e(\d+)", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex ChineseEpisodeRegex = new Regex(@"第(\d+)[集话話]", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex EpisodeSuffixRegex = new Regex(@"(\d+)[集话話]", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex EpisodeMarkerRegex = new Regex(@"(?<![a-z0-9])(?:ep|e)(\d+)(?![a-z0-9])", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex SeasonMarkerRegex = new Regex(@"(?<![a-z0-9])s(\d+)(?![a-z0-9])", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex IgnoredPhraseRegex = new Regex(@"(?<![a-z0-9])(?:[hx][ ._-]?(?:264|265)|web[ ._-]?dl|blu[ ._-]?ray|bd[ ._-]?rip|true[ ._-]?hd)(?![a-z0-9])", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex GenericTokenRegex = new Regex(@"[\p{L}\p{Nd}]+", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex AlnumPartsRegex = new Regex(@"\p{L}+|\p{Nd}+", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex IgnoredCodeRegex = new Regex(@"^(?:ma\d+p|\d{3,4}p|\d+bit)$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly HashSet<string> IgnoredWords = new HashSet<string>(StringComparer.Ordinal)
        {
            "jpsc", "jptc", "chs", "cht", "sc", "tc", "zh", "hans", "hant",
            "sup", "mkv", "ass", "srt",
            "flac", "aac", "ac3", "eac3", "dts", "truehd", "atmos", "ddp", "opus", "mp3", "vorbis", "lpcm", "pcm",
            "hevc", "avc", "x264", "x265", "h264", "h265", "xvid", "divx", "vp9", "av1",
            "bdrip", "bluray", "web", "webdl", "dl", "webrip", "hdtv", "dvdrip", "hdrip", "remux",
            "no", "the", "and", "season", "episode",
            "hdr", "hdr10", "sdr"
        };

        public static string[] LanguageCodes
        {
            get { return (string[])KnownLanguageCodes.Clone(); }
        }

        public static string FindTool()
        {
            string exeName = IsWindows ? "mkvmerge.exe" : "mkvmerge";
            List<string> candidates = new List<string>();
            HashSet<string> seen = new HashSet<string>(IsWindows ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

            string baseDir = SafeGetEnvironmentValue(delegate { return AppDomain.CurrentDomain.BaseDirectory; });
            if (!string.IsNullOrWhiteSpace(baseDir))
            {
                baseDir = TrimTrailingSeparators(baseDir.Trim());
                AddToolCandidate(candidates, seen, Path.Combine(baseDir, "tools", "mkvtoolnix", exeName));
                AddToolCandidate(candidates, seen, Path.Combine(baseDir, "tools", exeName));
                if (!IsWindows)
                {
                    AddToolCandidate(candidates, seen, Path.Combine(baseDir, "tools", "mkvtoolnix", "MKVToolNix.app", "Contents", "MacOS", "mkvmerge"));
                    AddToolCandidate(candidates, seen, Path.Combine(baseDir, "Contents", "Resources", "tools", "mkvtoolnix", exeName));
                    AddToolCandidate(candidates, seen, Path.Combine(baseDir, "Contents", "Resources", "tools", exeName));
                    string contentsDir = FindContentsDirectory(baseDir);
                    if (contentsDir != null)
                    {
                        AddToolCandidate(candidates, seen, Path.Combine(contentsDir, "Resources", "tools", "mkvtoolnix", exeName));
                        AddToolCandidate(candidates, seen, Path.Combine(contentsDir, "Resources", "tools", exeName));
                        AddToolCandidate(candidates, seen, Path.Combine(contentsDir, "Resources", "tools", "mkvtoolnix", "MKVToolNix.app", "Contents", "MacOS", "mkvmerge"));
                    }
                }
            }

            if (!IsWindows)
            {
                AddToolCandidate(candidates, seen, "/Applications/MKVToolNix.app/Contents/MacOS/mkvmerge");
                AddToolCandidate(candidates, seen, "/opt/homebrew/bin/mkvmerge");
                AddToolCandidate(candidates, seen, "/usr/local/bin/mkvmerge");
                AddToolCandidate(candidates, seen, "/home/linuxbrew/.linuxbrew/bin/mkvmerge");
            }
            else
            {
                string[] roots = new string[]
                {
                    SafeGetFolder(Environment.SpecialFolder.ProgramFiles),
                    SafeGetFolder(Environment.SpecialFolder.ProgramFilesX86),
                    SafeGetEnvironmentVariable("ProgramFiles"),
                    SafeGetEnvironmentVariable("ProgramFiles(x86)"),
                    SafeGetEnvironmentVariable("ProgramW6432")
                };
                foreach (string rawRoot in roots)
                {
                    string root = (rawRoot ?? "").Trim();
                    if (root.Length == 0) continue;
                    bool rooted;
                    try { rooted = Path.IsPathRooted(root); }
                    catch (ArgumentException) { rooted = false; }
                    if (!rooted) continue;
                    AddToolCandidate(candidates, seen, Path.Combine(root, "MKVToolNix", exeName));
                }
            }

            string pathValue = SafeGetEnvironmentVariable("PATH");
            if (!string.IsNullOrEmpty(pathValue))
            {
                string[] entries = pathValue.Split(Path.PathSeparator);
                foreach (string rawEntry in entries)
                {
                    string entry = (rawEntry ?? "").Trim();
                    if (entry.Length >= 2 && entry[0] == '"' && entry[entry.Length - 1] == '"')
                        entry = entry.Substring(1, entry.Length - 2).Trim();
                    if (entry.Length == 0) continue;
                    bool rooted;
                    try { rooted = Path.IsPathRooted(entry); }
                    catch (ArgumentException) { rooted = false; }
                    if (!rooted) continue;
                    string fullEntry;
                    try { fullEntry = Path.GetFullPath(entry); }
                    catch (ArgumentException) { continue; }
                    catch (NotSupportedException) { continue; }
                    catch (PathTooLongException) { continue; }
                    AddToolCandidate(candidates, seen, Path.Combine(fullEntry, exeName));
                }
            }

            for (int i = 0; i < candidates.Count; i++)
            {
                try
                {
                    if (File.Exists(candidates[i])) return candidates[i];
                }
                catch (Exception)
                {
                }
            }
            return string.Empty;
        }

        public static string LanguageName(string code)
        {
            if (string.IsNullOrWhiteSpace(code)) return DefaultLanguageName;
            string value = code.Trim();
            for (int i = 0; i < KnownLanguageCodes.Length; i++)
            {
                if (string.Equals(KnownLanguageCodes[i], value, StringComparison.OrdinalIgnoreCase))
                    return KnownLanguageNames[i];
            }
            string normalized = null;
            if (value.Length <= MaxLanguageLength && IsAllowedLanguageCharacters(value))
                normalized = NormalizeBcp47(value);
            if (normalized != null) return normalized;
            return value;
        }

        public static string[] Scan(string directory, string extension)
        {
            if (string.IsNullOrWhiteSpace(directory))
                throw new ArgumentException("扫描目录不能为空。", "directory");
            if (string.IsNullOrWhiteSpace(extension) || extension.Length < 2 || extension[0] != '.')
                throw new ArgumentException("扩展名必须以点开头，例如 .mkv 或 .sup。", "extension");
            if (extension.IndexOf('/') >= 0 || extension.IndexOf('\\') >= 0 || extension.IndexOf('*') >= 0 || extension.IndexOf('?') >= 0)
                throw new ArgumentException("扩展名无效：" + extension, "extension");

            string fullDirectory;
            try { fullDirectory = Path.GetFullPath(directory); }
            catch (ArgumentException ex) { throw new ArgumentException("扫描目录无效：" + directory, "directory", ex); }
            catch (NotSupportedException ex) { throw new ArgumentException("扫描目录无效：" + directory, "directory", ex); }
            catch (PathTooLongException ex) { throw new ArgumentException("扫描目录无效：" + directory, "directory", ex); }
            if (!Directory.Exists(fullDirectory))
                throw new DirectoryNotFoundException("扫描目录不存在：" + fullDirectory);

            string[] files;
            try { files = Directory.GetFiles(fullDirectory); }
            catch (IOException ex) { throw new IOException("无法读取扫描目录：" + fullDirectory + "：" + ex.Message, ex); }
            catch (UnauthorizedAccessException ex) { throw new UnauthorizedAccessException("无法读取扫描目录：" + fullDirectory + "：" + ex.Message, ex); }

            List<string> matches = new List<string>();
            for (int i = 0; i < files.Length; i++)
            {
                string fileExtension = Path.GetExtension(files[i]);
                if (string.Equals(fileExtension, extension, StringComparison.OrdinalIgnoreCase))
                    matches.Add(Path.GetFullPath(files[i]));
            }
            matches.Sort(delegate(string left, string right)
            {
                int compared = StringComparer.OrdinalIgnoreCase.Compare(left, right);
                if (compared != 0) return compared;
                return StringComparer.Ordinal.Compare(left, right);
            });
            return matches.ToArray();
        }

        public static MuxPair[] Match(string[] videos, string[] subtitles)
        {
            if (videos == null) videos = new string[0];
            List<string> subtitleList = new List<string>();
            if (subtitles != null)
            {
                for (int i = 0; i < subtitles.Length; i++)
                {
                    if (subtitles[i] != null) subtitleList.Add(subtitles[i]);
                }
            }
            string[] subtitleArray = subtitleList.ToArray();
            int videoCount = videos.Length;
            int subtitleCount = subtitleArray.Length;

            string[] videoStems = new string[videoCount];
            string[] subtitleStems = new string[subtitleCount];
            for (int i = 0; i < videoCount; i++) videoStems[i] = Stem(videos[i]);
            for (int j = 0; j < subtitleCount; j++) subtitleStems[j] = Stem(subtitleArray[j]);

            List<int>[] exactCandidates = new List<int>[videoCount];
            for (int i = 0; i < videoCount; i++)
            {
                exactCandidates[i] = new List<int>();
                if (string.IsNullOrWhiteSpace(videos[i])) continue;
                for (int j = 0; j < subtitleCount; j++)
                {
                    if (string.Equals(videoStems[i], subtitleStems[j], StringComparison.OrdinalIgnoreCase))
                        exactCandidates[i].Add(j);
                }
            }

            List<NameTokens> subtitleTokens = new List<NameTokens>();
            for (int j = 0; j < subtitleCount; j++) subtitleTokens.Add(Tokenize(subtitleStems[j]));
            NameTokens[] videoTokens = new NameTokens[videoCount];
            List<int>[] keywordCandidates = new List<int>[videoCount];
            for (int i = 0; i < videoCount; i++)
            {
                keywordCandidates[i] = new List<int>();
                if (string.IsNullOrWhiteSpace(videos[i])) continue;
                if (exactCandidates[i].Count > 0) continue;
                videoTokens[i] = Tokenize(videoStems[i]);
                for (int j = 0; j < subtitleCount; j++)
                {
                    if (KeywordMatch(videoTokens[i], subtitleTokens[j]))
                        keywordCandidates[i].Add(j);
                }
            }

            bool[] exactClaimed = new bool[subtitleCount];
            int[] exactSelectedCount = new int[subtitleCount];
            for (int i = 0; i < videoCount; i++)
            {
                for (int k = 0; k < exactCandidates[i].Count; k++)
                    exactClaimed[exactCandidates[i][k]] = true;
                if (exactCandidates[i].Count == 1)
                    exactSelectedCount[exactCandidates[i][0]]++;
            }

            int[] keywordOccurrences = new int[subtitleCount];
            for (int i = 0; i < videoCount; i++)
            {
                for (int k = 0; k < keywordCandidates[i].Count; k++)
                    keywordOccurrences[keywordCandidates[i][k]]++;
            }

            MuxPair[] pairs = new MuxPair[videoCount];
            for (int i = 0; i < videoCount; i++)
            {
                string video = videos[i] ?? "";
                if (string.IsNullOrWhiteSpace(videos[i]))
                {
                    pairs[i] = new MuxPair(video, "", "none");
                    continue;
                }
                if (exactCandidates[i].Count > 0)
                {
                    if (exactCandidates[i].Count == 1 && exactSelectedCount[exactCandidates[i][0]] == 1)
                        pairs[i] = new MuxPair(video, subtitleArray[exactCandidates[i][0]], "exact");
                    else
                        pairs[i] = new MuxPair(video, "", "ambiguous");
                    continue;
                }
                List<int> keyword = keywordCandidates[i];
                if (keyword.Count == 0)
                {
                    pairs[i] = new MuxPair(video, "", "none");
                }
                else if (keyword.Count > 1)
                {
                    pairs[i] = new MuxPair(video, "", "ambiguous");
                }
                else
                {
                    int j = keyword[0];
                    if (exactClaimed[j] || keywordOccurrences[j] > 1)
                        pairs[i] = new MuxPair(video, "", "ambiguous");
                    else
                        pairs[i] = new MuxPair(video, subtitleArray[j], "keyword");
                }
            }
            return pairs;
        }

        public static string Run(string tool, string video, string subtitle, string outputParent, string language, bool overwrite, Action<string> log, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            string toolFull = ResolveToolPath(tool);
            string languageCode;
            string trackName;
            ResolveLanguage(language, out languageCode, out trackName);
            string videoFull = ResolveExistingPath(video, "视频", "video");
            string subtitleFull = ResolveExistingPath(subtitle, "字幕", "subtitle");

            string sourceDirectory = null;
            long sourceLength = 0;
            long sourceModifiedTicks = 0;
            string outputDirectory;
            if (overwrite)
            {
                sourceDirectory = Path.GetDirectoryName(videoFull);
                if (string.IsNullOrEmpty(sourceDirectory))
                    throw new ArgumentException("源视频所在目录无效：" + videoFull, "video");
                if (IsLink(sourceDirectory) || !Directory.Exists(sourceDirectory))
                    throw new InvalidOperationException("源视频所在目录无效或为符号链接：" + sourceDirectory);
                CaptureSourceSnapshot(videoFull, out sourceLength, out sourceModifiedTicks);
                outputDirectory = sourceDirectory;
            }
            else
            {
                if (string.IsNullOrWhiteSpace(outputParent))
                    throw new ArgumentException("输出目录不能为空。", "outputParent");
                string parentFull;
                try { parentFull = Path.GetFullPath(outputParent); }
                catch (ArgumentException ex) { throw new ArgumentException("输出目录无效：" + outputParent, "outputParent", ex); }
                catch (NotSupportedException ex) { throw new ArgumentException("输出目录无效：" + outputParent, "outputParent", ex); }
                catch (PathTooLongException ex) { throw new ArgumentException("输出目录无效：" + outputParent, "outputParent", ex); }
                if (!Directory.Exists(parentFull))
                {
                    try { Directory.CreateDirectory(parentFull); }
                    catch (IOException ex) { throw new InvalidOperationException("无法创建输出目录：" + parentFull + "：" + ex.Message, ex); }
                    catch (UnauthorizedAccessException ex) { throw new InvalidOperationException("无法创建输出目录：" + parentFull + "：" + ex.Message, ex); }
                    catch (NotSupportedException ex) { throw new InvalidOperationException("无法创建输出目录：" + parentFull + "：" + ex.Message, ex); }
                }
                if (!Directory.Exists(parentFull))
                    throw new InvalidOperationException("输出目录无效：" + parentFull);
                string expectedMuxDirectory = Path.Combine(parentFull, "已封装");
                if (IsLink(expectedMuxDirectory) || File.Exists(expectedMuxDirectory))
                    throw new InvalidOperationException("“已封装”子目录位置无效或为符号链接：" + expectedMuxDirectory);
                outputDirectory = parentFull;
            }

            string tempOutput = CreateTempPath(outputDirectory);
            try
            {
                token.ThrowIfCancellationRequested();

                MuxIdentifyInfo videoInfo = Identify(toolFull, videoFull, outputDirectory, "视频", log, overwrite, token);
                List<MuxTrack> videoTracks = ValidateVideoTracks(videoInfo, videoFull);
                token.ThrowIfCancellationRequested();

                MuxIdentifyInfo subtitleInfo = Identify(toolFull, subtitleFull, outputDirectory, "字幕", log, overwrite, token);
                MuxTrack subtitleTrack = ValidateSubtitleTrack(subtitleInfo, subtitleFull);
                token.ThrowIfCancellationRequested();

                List<string> args = BuildMuxArguments(tempOutput, videoTracks, videoFull, subtitleFull, subtitleTrack, languageCode, trackName);
                List<string> muxLines = new List<string>();
                object lineGate = new object();
                Action<string> onMuxLine = delegate(string line)
                {
                    string text = (line ?? "").Trim();
                    if (text.Length == 0) return;
                    text = LimitLine(text, MaxDiagnosticChars);
                    lock (lineGate)
                    {
                        if (muxLines.Count < 200) muxLines.Add(text);
                    }
                    SafeLog(log, "mkvmerge：" + text);
                };

                ProcessResult muxResult = RunProcess(toolFull, args, outputDirectory, onMuxLine, onMuxLine, token);
                token.ThrowIfCancellationRequested();
                if (muxResult.ExitCode != 0 && muxResult.ExitCode != 1)
                    throw new InvalidOperationException("mkvmerge 封装失败（退出码 " + muxResult.ExitCode.ToString(CultureInfo.InvariantCulture) + "）：" + Summarize(muxResult.StandardError, muxResult.StandardOutput, muxLines));
                if (muxResult.ExitCode == 1)
                {
                    SafeLog(log, "mkvmerge 封装完成但有警告（退出码 1）。");
                    if (muxResult.StandardError.Trim().Length > 0)
                        SafeLog(log, "警告：" + LimitLine(Collapse(muxResult.StandardError), MaxDiagnosticChars));
                    lock (lineGate)
                    {
                        int start = muxLines.Count > 20 ? muxLines.Count - 20 : 0;
                        for (int i = start; i < muxLines.Count; i++) SafeLog(log, "警告：" + muxLines[i]);
                    }
                    if (overwrite)
                    {
                        string detail = Summarize(muxResult.StandardError, muxResult.StandardOutput, muxLines);
                        throw new InvalidOperationException("无法安全覆盖原文件：mkvmerge 封装存在警告（退出码 1：" + detail + "），已拒绝替换。请改为另存输出并检查日志。");
                    }
                }

                MuxIdentifyInfo resultInfo = Identify(toolFull, tempOutput, outputDirectory, "封装结果", log, overwrite, token);
                ValidateResultTracks(videoTracks, resultInfo, languageCode, trackName);
                if (overwrite)
                {
                    ValidateOverwriteResult(videoTracks, videoInfo, resultInfo, tempOutput);
                    token.ThrowIfCancellationRequested();
                    if (IsLink(sourceDirectory) || !Directory.Exists(sourceDirectory))
                        throw new InvalidOperationException("源视频所在目录无效或为符号链接：" + sourceDirectory);
                    string tempDirectory = Path.GetDirectoryName(tempOutput);
                    StringComparison pathComparison = IsWindows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
                    if (string.IsNullOrEmpty(tempDirectory) || !string.Equals(tempDirectory, sourceDirectory, pathComparison))
                        throw new InvalidOperationException("临时封装文件不在源视频所在目录，无法安全替换。");
                    RequireSourceUnchanged(videoFull, sourceLength, sourceModifiedTicks);
                    if (!File.Exists(tempOutput) || IsLink(tempOutput))
                        throw new InvalidOperationException("无法安全覆盖原文件：封装输出文件缺失，已拒绝替换。请改为另存输出并检查日志。");
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        ReplaceTempWithSource(tempOutput, videoFull);
                    }
                    catch (InvalidOperationException) { throw; }
                    catch (IOException ex) { throw new InvalidOperationException("无法原子替换源视频，原文件未改动：" + ex.Message, ex); }
                    catch (UnauthorizedAccessException ex) { throw new InvalidOperationException("无法原子替换源视频，原文件未改动：" + ex.Message, ex); }
                    catch (NotSupportedException ex) { throw new InvalidOperationException("无法原子替换源视频，原文件未改动：" + ex.Message, ex); }
                    return videoFull;
                }
                else
                {
                    ValidatePreservation(videoInfo, resultInfo, false);
                    token.ThrowIfCancellationRequested();
                    string published = Publish(tempOutput, outputDirectory, videoFull, token);
                    return published;
                }
            }
            finally
            {
                DeleteTempFile(tempOutput, log);
            }
        }

        private static void AddToolCandidate(List<string> candidates, HashSet<string> seen, string candidate)
        {
            if (string.IsNullOrEmpty(candidate)) return;
            string full;
            try { full = Path.GetFullPath(candidate); }
            catch (ArgumentException) { return; }
            catch (NotSupportedException) { return; }
            catch (PathTooLongException) { return; }
            catch (IOException) { return; }
            if (seen.Add(full)) candidates.Add(full);
        }

        private static string SafeGetEnvironmentVariable(string name)
        {
            try { return Environment.GetEnvironmentVariable(name) ?? ""; }
            catch (Exception) { return ""; }
        }

        private static string SafeGetEnvironmentValue(Func<string> getter)
        {
            try { return getter() ?? ""; }
            catch (Exception) { return ""; }
        }

        private static string SafeGetFolder(Environment.SpecialFolder folder)
        {
            try { return Environment.GetFolderPath(folder) ?? ""; }
            catch (Exception) { return ""; }
        }

        private static string TrimTrailingSeparators(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            string trimmed = path;
            while (trimmed.Length > 1)
            {
                char last = trimmed[trimmed.Length - 1];
                if (last != Path.DirectorySeparatorChar && last != Path.AltDirectorySeparatorChar) break;
                string root = null;
                try { root = Path.GetPathRoot(trimmed); }
                catch (ArgumentException) { root = null; }
                if (!string.IsNullOrEmpty(root) && trimmed.Length <= root.Length) break;
                trimmed = trimmed.Substring(0, trimmed.Length - 1);
            }
            return trimmed;
        }

        private static string FindContentsDirectory(string baseDir)
        {
            string current;
            try { current = Path.GetFullPath(baseDir); }
            catch (ArgumentException) { return null; }
            catch (NotSupportedException) { return null; }
            catch (PathTooLongException) { return null; }
            for (int depth = 0; depth < 6; depth++)
            {
                string name = "";
                try { name = Path.GetFileName(current); }
                catch (ArgumentException) { name = ""; }
                if (string.Equals(name, "Contents", StringComparison.OrdinalIgnoreCase)) return current;
                string parent;
                try { parent = Path.GetDirectoryName(current); }
                catch (ArgumentException) { parent = null; }
                if (string.IsNullOrEmpty(parent)) break;
                if (string.Equals(parent, current, IsWindows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)) break;
                current = parent;
            }
            return null;
        }

        private static string ResolveToolPath(string tool)
        {
            if (string.IsNullOrWhiteSpace(tool))
                throw new ArgumentException("mkvmerge 工具路径不能为空。", "tool");
            string input = tool.Trim();
            bool rooted;
            try { rooted = Path.IsPathRooted(input); }
            catch (ArgumentException) { rooted = false; }
            if (!rooted)
                throw new ArgumentException("mkvmerge 工具路径必须是绝对路径：" + tool, "tool");
            if (IsWindows)
            {
                string root;
                try { root = Path.GetPathRoot(input); }
                catch (ArgumentException) { root = null; }
                if (string.IsNullOrEmpty(root) || root.Length < 3)
                    throw new ArgumentException("mkvmerge 工具路径必须是绝对路径：" + tool, "tool");
            }
            string full;
            try { full = Path.GetFullPath(input); }
            catch (ArgumentException ex) { throw new ArgumentException("mkvmerge 工具路径无效：" + tool, "tool", ex); }
            catch (NotSupportedException ex) { throw new ArgumentException("mkvmerge 工具路径无效：" + tool, "tool", ex); }
            catch (PathTooLongException ex) { throw new ArgumentException("mkvmerge 工具路径无效：" + tool, "tool", ex); }
            if (!File.Exists(full))
                throw new InvalidOperationException("封装组件不存在：" + full);
            return full;
        }

        private static string ResolveExistingPath(string path, string label, string parameterName)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException(label + "路径不能为空。", parameterName);
            string full;
            try { full = Path.GetFullPath(path); }
            catch (ArgumentException ex) { throw new ArgumentException(label + "路径无效：" + path, parameterName, ex); }
            catch (NotSupportedException ex) { throw new ArgumentException(label + "路径无效：" + path, parameterName, ex); }
            catch (PathTooLongException ex) { throw new ArgumentException(label + "路径无效：" + path, parameterName, ex); }
            if (!File.Exists(full))
                throw new InvalidOperationException(label + "文件不存在：" + full);
            return full;
        }

        private static void ResolveLanguage(string language, out string code, out string trackName)
        {
            if (string.IsNullOrWhiteSpace(language))
            {
                code = DefaultLanguageCode;
                trackName = DefaultLanguageName;
                return;
            }
            if (language.Length > MaxLanguageLength || !IsAllowedLanguageCharacters(language))
                throw new ArgumentException("封装语言无效：请选择受支持的语言或填写标准化 BCP47 代码。", "language");
            for (int i = 0; i < KnownLanguageCodes.Length; i++)
            {
                if (string.Equals(KnownLanguageCodes[i], language, StringComparison.OrdinalIgnoreCase))
                {
                    code = KnownLanguageCodes[i];
                    trackName = KnownLanguageNames[i];
                    return;
                }
            }
            string normalized = NormalizeBcp47(language);
            if (normalized == null)
                throw new ArgumentException("封装语言无效：请选择受支持的语言或填写标准化 BCP47 代码。", "language");
            code = normalized;
            trackName = normalized;
        }

        private static bool IsAllowedLanguageCharacters(string value)
        {
            for (int i = 0; i < value.Length; i++)
            {
                char character = value[i];
                bool allowed = (character >= 'a' && character <= 'z')
                    || (character >= 'A' && character <= 'Z')
                    || (character >= '0' && character <= '9')
                    || character == '-';
                if (!allowed) return false;
            }
            return true;
        }

        private static string NormalizeBcp47(string value)
        {
            if (string.IsNullOrEmpty(value)) return null;
            string[] parts = value.Split('-');
            if (parts.Length == 0) return null;
            string primary = parts[0];
            if (primary.Length < 2 || primary.Length > 8 || !IsAsciiLetters(primary)) return null;
            StringBuilder builder = new StringBuilder(value.Length);
            builder.Append(primary.ToLowerInvariant());
            for (int i = 1; i < parts.Length; i++)
            {
                string part = parts[i];
                if (part.Length < 1 || part.Length > 8 || !IsAsciiAlphaNumeric(part)) return null;
                string normalized;
                if (part.Length == 4 && IsAsciiLetters(part))
                    normalized = char.ToUpperInvariant(part[0]) + part.Substring(1).ToLowerInvariant();
                else if (part.Length == 2 && IsAsciiLetters(part))
                    normalized = part.ToUpperInvariant();
                else
                    normalized = part.ToLowerInvariant();
                builder.Append('-').Append(normalized);
            }
            return builder.ToString();
        }

        private static bool IsAsciiLetters(string value)
        {
            for (int i = 0; i < value.Length; i++)
            {
                char character = value[i];
                if (!((character >= 'a' && character <= 'z') || (character >= 'A' && character <= 'Z'))) return false;
            }
            return true;
        }

        private static bool IsAsciiAlphaNumeric(string value)
        {
            for (int i = 0; i < value.Length; i++)
            {
                char character = value[i];
                bool allowed = (character >= 'a' && character <= 'z')
                    || (character >= 'A' && character <= 'Z')
                    || (character >= '0' && character <= '9');
                if (!allowed) return false;
            }
            return true;
        }

        private static string Stem(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return "";
            string name = Path.GetFileName(path);
            if (string.IsNullOrWhiteSpace(name)) name = path;
            return Path.GetFileNameWithoutExtension(name);
        }

        private static bool KeywordMatch(NameTokens video, NameTokens subtitle)
        {
            if (!video.Seasons.SetEquals(subtitle.Seasons)) return false;
            if (!video.Numbers.SetEquals(subtitle.Numbers)) return false;
            int shorter = Math.Min(video.Words.Count, subtitle.Words.Count);
            if (shorter == 0) return false;
            int common = 0;
            foreach (string word in video.Words)
            {
                if (subtitle.Words.Contains(word)) common++;
            }
            if (common == 0) return false;
            if (common < Math.Min(2, shorter)) return false;
            return common * 4 >= shorter * 3;
        }

        private static NameTokens Tokenize(string text)
        {
            NameTokens tokens = new NameTokens();
            string work = (text ?? "").ToLowerInvariant();
            work = ConsumeMatches(work, SeasonEpisodeRegex, tokens, 0);
            work = ConsumeMatches(work, ChineseEpisodeRegex, tokens, 1);
            work = ConsumeMatches(work, EpisodeSuffixRegex, tokens, 1);
            work = ConsumeMatches(work, EpisodeMarkerRegex, tokens, 1);
            work = ConsumeMatches(work, SeasonMarkerRegex, tokens, 4);
            work = ConsumeMatches(work, IgnoredPhraseRegex, tokens, -1);

            MatchCollection tokenMatches = GenericTokenRegex.Matches(work);
            foreach (Match tokenMatch in tokenMatches)
            {
                string token = tokenMatch.Value;
                if (IgnoredWords.Contains(token) || IgnoredCodeRegex.IsMatch(token)) continue;
                MatchCollection parts = AlnumPartsRegex.Matches(token);
                foreach (Match part in parts)
                {
                    string value = part.Value;
                    if (char.IsDigit(value[0]))
                        tokens.Numbers.Add(NormalizeNumber(value));
                    else if (!IgnoredWords.Contains(value))
                        tokens.Words.Add(value);
                }
            }
            return tokens;
        }

        private static string ConsumeMatches(string work, Regex regex, NameTokens tokens, int kind)
        {
            MatchCollection matches = regex.Matches(work);
            if (matches.Count == 0) return work;
            char[] characters = work.ToCharArray();
            foreach (Match match in matches)
            {
                if (kind == 0)
                {
                    tokens.Seasons.Add(NormalizeNumber(match.Groups[1].Value));
                    tokens.Numbers.Add(NormalizeNumber(match.Groups[2].Value));
                }
                else if (kind == 1 || kind == 2 || kind == 3)
                {
                    tokens.Numbers.Add(NormalizeNumber(match.Groups[1].Value));
                }
                else if (kind == 4)
                {
                    tokens.Seasons.Add(NormalizeNumber(match.Groups[1].Value));
                }
                for (int i = match.Index; i < match.Index + match.Length; i++) characters[i] = ' ';
            }
            return new string(characters);
        }

        private static string NormalizeNumber(string value)
        {
            if (string.IsNullOrEmpty(value)) return "0";
            StringBuilder builder = new StringBuilder(value.Length);
            bool started = false;
            for (int i = 0; i < value.Length; i++)
            {
                char character = value[i];
                double numeric = char.GetNumericValue(character);
                int digit = numeric >= 0 && numeric <= 9 ? (int)numeric : 0;
                if (digit == 0 && !started) continue;
                started = true;
                builder.Append((char)('0' + digit));
            }
            return builder.Length == 0 ? "0" : builder.ToString();
        }

        private static bool IsLink(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            try
            {
                FileAttributes attributes = File.GetAttributes(path);
                return (attributes & FileAttributes.ReparsePoint) != 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static bool PathExists(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            try
            {
                if (File.Exists(path) || Directory.Exists(path)) return true;
            }
            catch (Exception)
            {
            }
            return IsLink(path);
        }

        private static void CaptureSourceSnapshot(string path, out long length, out long modifiedTicks)
        {
            length = 0;
            modifiedTicks = 0;
            if (IsLink(path))
                throw new InvalidOperationException("源视频不能是符号链接：" + path);
            try
            {
                FileInfo info = new FileInfo(path);
                if (!info.Exists)
                    throw new InvalidOperationException("源视频不存在或无效：" + path);
                FileAttributes attributes = info.Attributes;
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException("源视频不能是符号链接：" + path);
                length = info.Length;
                modifiedTicks = info.LastWriteTimeUtc.Ticks;
            }
            catch (InvalidOperationException)
            {
                throw;
            }
            catch (IOException ex)
            {
                throw new InvalidOperationException("无法读取源视频状态：" + path + "：" + ex.Message, ex);
            }
            catch (UnauthorizedAccessException ex)
            {
                throw new InvalidOperationException("无法读取源视频状态：" + path + "：" + ex.Message, ex);
            }
            catch (NotSupportedException ex)
            {
                throw new InvalidOperationException("无法读取源视频状态：" + path + "：" + ex.Message, ex);
            }
        }

        private static void RequireSourceUnchanged(string path, long expectedLength, long expectedModifiedTicks)
        {
            long currentLength;
            long currentModifiedTicks;
            CaptureSourceSnapshot(path, out currentLength, out currentModifiedTicks);
            if (currentLength != expectedLength || currentModifiedTicks != expectedModifiedTicks)
                throw new InvalidOperationException("无法安全覆盖原文件：源视频自封装开始后已发生变化，已拒绝替换。请重新扫描并提交。");
        }

        private static string CreateTempPath(string directory)
        {
            for (int attempt = 0; attempt < 20; attempt++)
            {
                string candidate = Path.Combine(directory, ".supcraft-" + Guid.NewGuid().ToString("N") + ".tmp.mkv");
                if (!PathExists(candidate)) return candidate;
            }
            throw new InvalidOperationException("无法生成临时封装文件路径。");
        }

        private static void DeleteTempFile(string tempPath, Action<string> log)
        {
            if (string.IsNullOrEmpty(tempPath)) return;
            try
            {
                if (File.Exists(tempPath) || IsLink(tempPath)) File.Delete(tempPath);
            }
            catch (Exception ex)
            {
                SafeLog(log, "清理临时文件失败：" + ex.Message);
            }
        }

        private static void ReplaceTempWithSource(string tempOutput, string sourcePath)
        {
#if NET
            if (OperatingSystem.IsWindows())
            {
                File.Replace(tempOutput, sourcePath, null, true);
                return;
            }
            try
            {
                UnixFileMode originalMode = File.GetUnixFileMode(sourcePath);
                File.SetUnixFileMode(tempOutput, originalMode);
            }
            catch (IOException ex)
            {
                throw new InvalidOperationException("无法设置临时封装文件权限，原文件未改动：" + ex.Message, ex);
            }
            catch (UnauthorizedAccessException ex)
            {
                throw new InvalidOperationException("无法设置临时封装文件权限，原文件未改动：" + ex.Message, ex);
            }
            catch (NotSupportedException ex)
            {
                throw new InvalidOperationException("无法设置临时封装文件权限，原文件未改动：" + ex.Message, ex);
            }
            File.Move(tempOutput, sourcePath, true);
#else
            File.Replace(tempOutput, sourcePath, null, true);
#endif
        }

        private static string Publish(string tempOutput, string outputParent, string sourceVideoPath, CancellationToken token)
        {
            if (!File.Exists(tempOutput) || IsLink(tempOutput))
                throw new InvalidOperationException("未生成封装输出文件。");
            token.ThrowIfCancellationRequested();
            string muxDirectory = Path.Combine(outputParent, "已封装");
            if (IsLink(muxDirectory) || File.Exists(muxDirectory))
                throw new InvalidOperationException("“已封装”子目录位置无效或为符号链接：" + muxDirectory);
            if (!Directory.Exists(muxDirectory))
            {
                try { Directory.CreateDirectory(muxDirectory); }
                catch (IOException ex) { throw new InvalidOperationException("无法创建“已封装”目录：" + muxDirectory + "：" + ex.Message, ex); }
                catch (UnauthorizedAccessException ex) { throw new InvalidOperationException("无法创建“已封装”目录：" + muxDirectory + "：" + ex.Message, ex); }
                catch (NotSupportedException ex) { throw new InvalidOperationException("无法创建“已封装”目录：" + muxDirectory + "：" + ex.Message, ex); }
            }
            if (IsLink(muxDirectory) || !Directory.Exists(muxDirectory))
                throw new InvalidOperationException("“已封装”子目录位置无效或为符号链接：" + muxDirectory);
            string stem = Path.GetFileNameWithoutExtension(sourceVideoPath);
            if (string.IsNullOrWhiteSpace(stem)) stem = "output";
            for (int suffix = 0; suffix < 10000; suffix++)
            {
                token.ThrowIfCancellationRequested();
                string tag = suffix == 0 ? "" : " (" + suffix.ToString(CultureInfo.InvariantCulture) + ")";
                int stemBudget = MaxFilenameBytes - Encoding.UTF8.GetByteCount(tag) - Encoding.UTF8.GetByteCount(".mkv");
                string name = TruncateUtf8(stem, stemBudget) + tag + ".mkv";
                string destination = Path.Combine(muxDirectory, name);
                if (PathExists(destination)) continue;
                try
                {
                    File.Move(tempOutput, destination);
                    return destination;
                }
                catch (IOException ex)
                {
                    if (PathExists(destination) && suffix < 9999) continue;
                    throw new InvalidOperationException("无法发布封装输出：" + ex.Message, ex);
                }
                catch (UnauthorizedAccessException ex)
                {
                    throw new InvalidOperationException("无法写入封装输出目录：" + muxDirectory, ex);
                }
            }
            throw new InvalidOperationException("无法生成不重名的封装输出文件。");
        }

        private static string TruncateUtf8(string value, int maxBytes)
        {
            if (maxBytes <= 0) return "";
            if (Encoding.UTF8.GetByteCount(value) <= maxBytes) return value;
            StringBuilder builder = new StringBuilder();
            int used = 0;
            for (int i = 0; i < value.Length; i++)
            {
                char character = value[i];
                bool surrogatePair = char.IsHighSurrogate(character) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]);
                string piece = surrogatePair ? value.Substring(i, 2) : character.ToString();
                int bytes = Encoding.UTF8.GetByteCount(piece);
                if (used + bytes > maxBytes) break;
                builder.Append(piece);
                used += bytes;
                if (surrogatePair) i++;
            }
            return builder.ToString();
        }

        private static List<MuxTrack> ValidateVideoTracks(MuxIdentifyInfo info, string path)
        {
            if (!info.Recognized || !info.Supported)
                throw new InvalidOperationException("不是有效的 MKV 视频：" + path);
            if (!string.IsNullOrEmpty(info.ContainerType) && info.ContainerType.IndexOf("matroska", StringComparison.OrdinalIgnoreCase) < 0)
                throw new InvalidOperationException("不是有效的 MKV 视频：" + path);
            if (info.Tracks.Count == 0)
                throw new InvalidOperationException("不是有效的 MKV 视频：" + path);
            bool hasVideo = false;
            for (int i = 0; i < info.Tracks.Count; i++)
            {
                MuxTrack track = info.Tracks[i];
                if (track != null && string.Equals(track.Type, "video", StringComparison.OrdinalIgnoreCase))
                {
                    hasVideo = true;
                    break;
                }
            }
            if (!hasVideo)
                throw new InvalidOperationException("MKV 视频不含视频轨：" + path);
            return info.Tracks;
        }

        private static MuxTrack ValidateSubtitleTrack(MuxIdentifyInfo info, string path)
        {
            if (!info.Recognized || !info.Supported || info.Tracks.Count != 1)
                throw new InvalidOperationException("SUP 字幕必须是单轨 PGS：" + path);
            MuxTrack track = info.Tracks[0];
            if (track == null || !IsSubtitle(track.Type) || track.Codec.IndexOf("PGS", StringComparison.OrdinalIgnoreCase) < 0)
                throw new InvalidOperationException("SUP 字幕必须是单轨 PGS：" + path);
            return track;
        }

        private static void ValidateResultTracks(List<MuxTrack> originals, MuxIdentifyInfo result, string expectedLanguage, string expectedTrackName)
        {
            if (!result.Recognized || !result.Supported || result.Tracks.Count != originals.Count + 1)
                throw new InvalidOperationException("封装结果的新增轨道数量不正确。");
            for (int i = 0; i < originals.Count; i++)
            {
                MuxTrack actual = result.Tracks[i];
                if (IsSubtitle(originals[i].Type) && actual != null && actual.DefaultTrack.HasValue && actual.DefaultTrack.Value)
                    throw new InvalidOperationException("原有字幕轨道未关闭默认标志。");
            }
            MuxTrack added = result.Tracks[originals.Count];
            if (added == null || !IsSubtitle(added.Type) || added.Codec.IndexOf("PGS", StringComparison.OrdinalIgnoreCase) < 0)
                throw new InvalidOperationException("封装结果缺少新增的 PGS 字幕轨。");
            if (!string.Equals(added.Language, expectedLanguage, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("新增字幕轨语言不是 " + expectedLanguage + "。");
            if (!string.Equals(added.TrackName, expectedTrackName, StringComparison.Ordinal))
                throw new InvalidOperationException("新增字幕轨名称不是" + expectedTrackName + "。");
            if (!added.DefaultTrack.HasValue || !added.DefaultTrack.Value)
                throw new InvalidOperationException("新增字幕轨未设为默认。");
            if (added.ForcedTrack.HasValue && added.ForcedTrack.Value)
                throw new InvalidOperationException("新增字幕轨不能设为强制。");
        }

        private static void ValidatePreservation(MuxIdentifyInfo original, MuxIdentifyInfo result, bool forOverwrite)
        {
            if (original.AttachmentCount != result.AttachmentCount)
            {
                string message = "封装结果附件数量不一致（原 " + original.AttachmentCount.ToString(CultureInfo.InvariantCulture) + "，新 " + result.AttachmentCount.ToString(CultureInfo.InvariantCulture) + "）。";
                if (forOverwrite)
                    throw new InvalidOperationException("无法安全覆盖原文件：" + message + "已拒绝替换。请改为另存输出并检查日志。");
                throw new InvalidOperationException(message);
            }
            if (original.ChapterEntryCount != result.ChapterEntryCount)
            {
                string message = "封装结果章节条目总数不一致（原 " + original.ChapterEntryCount.ToString(CultureInfo.InvariantCulture) + "，新 " + result.ChapterEntryCount.ToString(CultureInfo.InvariantCulture) + "）。";
                if (forOverwrite)
                    throw new InvalidOperationException("无法安全覆盖原文件：" + message + "已拒绝替换。请改为另存输出并检查日志。");
                throw new InvalidOperationException(message);
            }
        }

        private static void ValidateOverwriteResult(List<MuxTrack> originals, MuxIdentifyInfo originalInfo, MuxIdentifyInfo result, string tempOutput)
        {
            for (int i = 0; i < originals.Count; i++)
            {
                MuxTrack expected = originals[i];
                MuxTrack actual = result.Tracks[i];
                if (!string.Equals(expected.Type, actual.Type, StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(expected.Codec, actual.Codec, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("无法安全覆盖原文件：封装结果改变了原有轨道类型或编码，已拒绝替换。请改为另存输出并检查日志。");
            }
            ValidatePreservation(originalInfo, result, true);
            if (!File.Exists(tempOutput) || IsLink(tempOutput))
                throw new InvalidOperationException("无法安全覆盖原文件：封装输出文件缺失，已拒绝替换。请改为另存输出并检查日志。");
            long outputLength;
            try
            {
                FileInfo info = new FileInfo(tempOutput);
                outputLength = info.Exists ? info.Length : 0;
            }
            catch (IOException ex)
            {
                throw new InvalidOperationException("无法安全覆盖原文件：无法读取封装输出文件（" + ex.Message + "），已拒绝替换。请改为另存输出并检查日志。", ex);
            }
            catch (UnauthorizedAccessException ex)
            {
                throw new InvalidOperationException("无法安全覆盖原文件：无法读取封装输出文件（" + ex.Message + "），已拒绝替换。请改为另存输出并检查日志。", ex);
            }
            if (outputLength <= 0)
                throw new InvalidOperationException("无法安全覆盖原文件：封装输出文件为空，已拒绝替换。请改为另存输出并检查日志。");
        }

        private static bool IsSubtitle(string type)
        {
            return type != null && type.StartsWith("subtitle", StringComparison.OrdinalIgnoreCase);
        }

        private static List<string> BuildMuxArguments(string tempOutput, List<MuxTrack> videoTracks, string videoPath, string subtitlePath, MuxTrack subtitleTrack, string languageCode, string trackName)
        {
            List<string> args = new List<string>();
            args.Add("--ui-language");
            args.Add(IsWindows ? "en" : "en_US");
            args.Add("-o");
            args.Add(tempOutput);
            for (int i = 0; i < videoTracks.Count; i++)
            {
                MuxTrack track = videoTracks[i];
                if (track != null && IsSubtitle(track.Type))
                {
                    args.Add("--default-track-flag");
                    args.Add(track.Id.ToString(CultureInfo.InvariantCulture) + ":no");
                }
            }
            args.Add(videoPath);
            string sid = subtitleTrack.Id.ToString(CultureInfo.InvariantCulture);
            args.Add("--language");
            args.Add(sid + ":" + languageCode);
            args.Add("--track-name");
            args.Add(sid + ":" + trackName);
            args.Add("--default-track-flag");
            args.Add(sid + ":yes");
            args.Add("--forced-display-flag");
            args.Add(sid + ":no");
            args.Add(subtitlePath);
            return args;
        }

        private static MuxIdentifyInfo Identify(string tool, string path, string workingDirectory, string label, Action<string> log, bool rejectWarnings, CancellationToken token)
        {
            List<string> args = new List<string>();
            args.Add("--ui-language");
            args.Add(IsWindows ? "en" : "en_US");
            args.Add("-J");
            args.Add(path);
            List<string> processWarnings = new List<string>();
            object warningGate = new object();
            Action<string> onError = delegate(string line)
            {
                string text = (line ?? "").Trim();
                if (text.Length == 0) return;
                text = LimitLine(text, MaxDiagnosticChars);
                lock (warningGate)
                {
                    if (processWarnings.Count < 200) processWarnings.Add(text);
                }
                SafeLog(log, "mkvmerge：" + text);
            };
            ProcessResult result = RunProcess(tool, args, workingDirectory, null, onError, token);
            token.ThrowIfCancellationRequested();
            if (result.ExitCode != 0 && result.ExitCode != 1)
                throw new InvalidOperationException("mkvmerge 无法识别" + label + "（退出码 " + result.ExitCode.ToString(CultureInfo.InvariantCulture) + "）：" + Summarize(result.StandardError, result.StandardOutput, processWarnings));
            if (result.ExitCode == 1)
            {
                SafeLog(log, "mkvmerge 识别" + label + "有警告（退出码 1）。");
                lock (warningGate)
                {
                    int start = processWarnings.Count > 20 ? processWarnings.Count - 20 : 0;
                    for (int i = start; i < processWarnings.Count; i++) SafeLog(log, "警告：" + processWarnings[i]);
                }
            }
            MuxIdentifyInfo info = ParseIdentify(result.StandardOutput);
            for (int i = 0; i < info.Warnings.Count; i++)
                SafeLog(log, "识别警告：" + LimitLine(info.Warnings[i], MaxDiagnosticChars));
            for (int i = 0; i < info.Errors.Count; i++)
                SafeLog(log, "识别错误：" + LimitLine(info.Errors[i], MaxDiagnosticChars));
            if (rejectWarnings)
            {
                List<string> issues = new List<string>();
                if (result.ExitCode == 1) issues.Add("退出码 1");
                if (info.Warnings.Count > 0) issues.Add("warnings：" + string.Join(" | ", info.Warnings.ToArray()));
                if (info.Errors.Count > 0) issues.Add("errors：" + string.Join(" | ", info.Errors.ToArray()));
                if (issues.Count > 0)
                {
                    string detail = LimitLine(Collapse(string.Join("；", issues.ToArray())), MaxDiagnosticChars);
                    SafeLog(log, "mkvmerge 识别" + label + "存在警告或错误：" + detail);
                    throw new InvalidOperationException("无法安全覆盖原文件：mkvmerge 识别" + label + "存在警告或错误（" + detail + "），已拒绝替换。请改为另存输出并检查日志。");
                }
            }
            return info;
        }

        private static MuxIdentifyInfo ParseIdentify(string json)
        {
            string text = json ?? "";
            if (text.Length > 0 && text[0] == '\uFEFF') text = text.Substring(1);
            text = text.Trim();
            MuxIdentifyJson root;
            if (text.Length == 0 || !TryDeserializeJson<MuxIdentifyJson>(text, out root) || root == null)
                throw new InvalidOperationException("mkvmerge 识别输出无效。");
            if (root.Tracks == null)
                throw new InvalidOperationException("mkvmerge 识别输出缺少轨道信息。");

            bool recognized = true;
            bool supported = true;
            string containerType = null;
            if (root.Container != null)
            {
                if (root.Container.Recognized.HasValue && !root.Container.Recognized.Value) recognized = false;
                if (root.Container.Supported.HasValue && !root.Container.Supported.Value) supported = false;
                containerType = root.Container.Type;
            }

            List<MuxTrack> tracks = new List<MuxTrack>();
            for (int index = 0; index < root.Tracks.Count; index++)
            {
                MuxTrackJson item = root.Tracks[index];
                if (item == null)
                    throw new InvalidOperationException("mkvmerge 识别输出格式无效。");
                int id = index;
                if (item.Id.HasValue) id = item.Id.Value;
                string type = item.Type ?? "";
                string codec = item.Codec ?? "";
                string language = null;
                string trackName = null;
                bool? defaultTrack = null;
                bool? forcedTrack = null;
                if (item.Properties != null)
                {
                    string languageIetf = item.Properties.LanguageIetf;
                    language = !string.IsNullOrWhiteSpace(languageIetf) ? languageIetf : item.Properties.Language;
                    trackName = item.Properties.TrackName;
                    defaultTrack = item.Properties.DefaultTrack;
                    forcedTrack = item.Properties.ForcedTrack;
                }
                tracks.Add(new MuxTrack(id, type, codec, language, trackName, defaultTrack, forcedTrack));
            }

            int attachmentCount = root.Attachments != null ? root.Attachments.Count : 0;
            long chapterEntryCount = ReadChapterEntryCount(text);
            List<string> warnings = ReadMessages(text, true);
            List<string> errors = ReadMessages(text, false);
            return new MuxIdentifyInfo(tracks, recognized, supported, containerType, attachmentCount, chapterEntryCount, warnings, errors);
        }

        private static List<string> ReadMessages(string text, bool warnings)
        {
            List<string> messages = new List<string>();
            bool parsed = false;
            if (warnings)
            {
                MuxWarningsArrayJson arrayValue;
                if (TryDeserializeJson<MuxWarningsArrayJson>(text, out arrayValue))
                {
                    parsed = true;
                    if (arrayValue != null && arrayValue.Warnings != null)
                    {
                        for (int i = 0; i < arrayValue.Warnings.Count; i++)
                        {
                            string item = arrayValue.Warnings[i];
                            if (item != null) messages.Add(item);
                        }
                    }
                }
                if (!parsed)
                {
                    MuxWarningsStringJson stringValue;
                    if (TryDeserializeJson<MuxWarningsStringJson>(text, out stringValue))
                    {
                        parsed = true;
                        if (stringValue != null && !string.IsNullOrEmpty(stringValue.Warnings)) messages.Add(stringValue.Warnings);
                    }
                }
                if (!parsed) messages.Add("识别结果含无法解析的警告信息");
            }
            else
            {
                MuxErrorsArrayJson arrayValue;
                if (TryDeserializeJson<MuxErrorsArrayJson>(text, out arrayValue))
                {
                    parsed = true;
                    if (arrayValue != null && arrayValue.Errors != null)
                    {
                        for (int i = 0; i < arrayValue.Errors.Count; i++)
                        {
                            string item = arrayValue.Errors[i];
                            if (item != null) messages.Add(item);
                        }
                    }
                }
                if (!parsed)
                {
                    MuxErrorsStringJson stringValue;
                    if (TryDeserializeJson<MuxErrorsStringJson>(text, out stringValue))
                    {
                        parsed = true;
                        if (stringValue != null && !string.IsNullOrEmpty(stringValue.Errors)) messages.Add(stringValue.Errors);
                    }
                }
                if (!parsed) messages.Add("识别结果含无法解析的错误信息");
            }
            return messages;
        }

        private static long ReadChapterEntryCount(string text)
        {
            MuxChaptersArrayJson arrayValue;
            if (TryDeserializeJson<MuxChaptersArrayJson>(text, out arrayValue))
            {
                if (arrayValue == null || arrayValue.Chapters == null) return 0;
                long total = 0;
                for (int i = 0; i < arrayValue.Chapters.Count; i++)
                {
                    MuxChapterJson chapter = arrayValue.Chapters[i];
                    if (chapter != null && chapter.NumEntries.HasValue) total += chapter.NumEntries.Value;
                }
                return total;
            }
            MuxChaptersObjectJson objectValue;
            if (TryDeserializeJson<MuxChaptersObjectJson>(text, out objectValue))
            {
                if (objectValue == null || objectValue.Chapters == null || !objectValue.Chapters.NumEntries.HasValue) return 0;
                return objectValue.Chapters.NumEntries.Value;
            }
            MuxChaptersNumberJson numberValue;
            if (TryDeserializeJson<MuxChaptersNumberJson>(text, out numberValue))
            {
                if (numberValue == null || !numberValue.Chapters.HasValue) return 0;
                return numberValue.Chapters.Value;
            }
            return 0;
        }

        private static T DeserializeJson<T>(string text) where T : class
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            using (MemoryStream stream = new MemoryStream(bytes))
            {
                DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(T));
                return (T)serializer.ReadObject(stream);
            }
        }

        private static bool TryDeserializeJson<T>(string text, out T value) where T : class
        {
            value = null;
            try
            {
                value = DeserializeJson<T>(text);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static ProcessResult RunProcess(string tool, List<string> args, string workingDirectory, Action<string> onOutputLine, Action<string> onErrorLine, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            ProcessStartInfo startInfo = new ProcessStartInfo();
            startInfo.FileName = tool;
#if NET
            foreach (string argument in args) startInfo.ArgumentList.Add(argument);
#else
            startInfo.Arguments = BuildArguments(args);
#endif
            startInfo.WorkingDirectory = workingDirectory;
            startInfo.UseShellExecute = false;
            startInfo.RedirectStandardInput = true;
            startInfo.RedirectStandardOutput = true;
            startInfo.RedirectStandardError = true;
            startInfo.CreateNoWindow = true;
            startInfo.StandardOutputEncoding = new UTF8Encoding(false);
            startInfo.StandardErrorEncoding = new UTF8Encoding(false);
            ConfigureEnvironment(startInfo);

            Process process = new Process();
            process.StartInfo = startInfo;
            try
            {
                bool started;
                try
                {
                    started = process.Start();
                }
                catch (Win32Exception ex)
                {
                    throw new InvalidOperationException("无法启动 mkvmerge 工具：" + ex.Message, ex);
                }
                catch (InvalidOperationException ex)
                {
                    throw new InvalidOperationException("无法启动 mkvmerge 工具：" + ex.Message, ex);
                }
                catch (IOException ex)
                {
                    throw new InvalidOperationException("无法启动 mkvmerge 工具：" + ex.Message, ex);
                }
                catch (PlatformNotSupportedException ex)
                {
                    throw new InvalidOperationException("无法启动 mkvmerge 工具：" + ex.Message, ex);
                }
                if (!started)
                    throw new InvalidOperationException("无法启动 mkvmerge 工具。");
                try { process.StandardInput.Close(); }
                catch (Exception) { }

                StringBuilder stdout = new StringBuilder();
                StringBuilder stderr = new StringBuilder();
                Thread outputThread = new Thread(delegate() { Pump(process.StandardOutput, stdout, onOutputLine); });
                outputThread.IsBackground = true;
                Thread errorThread = new Thread(delegate() { Pump(process.StandardError, stderr, onErrorLine); });
                errorThread.IsBackground = true;
                outputThread.Start();
                errorThread.Start();

                bool canceled = false;
                while (true)
                {
                    bool exited;
                    try { exited = process.WaitForExit(100); }
                    catch (InvalidOperationException) { exited = true; }
                    catch (Win32Exception) { exited = true; }
                    if (exited) break;
                    if (token.IsCancellationRequested)
                    {
                        canceled = true;
                        break;
                    }
                }
                if (canceled)
                {
                    KillProcess(process);
                    try { process.WaitForExit(5000); }
                    catch (Exception) { }
                    try { process.StandardOutput.Close(); }
                    catch (Exception) { }
                    try { process.StandardError.Close(); }
                    catch (Exception) { }
                    try { outputThread.Join(1000); }
                    catch (Exception) { }
                    try { errorThread.Join(1000); }
                    catch (Exception) { }
                    throw new OperationCanceledException(token);
                }

                process.WaitForExit();
                outputThread.Join(5000);
                errorThread.Join(5000);
                if (outputThread.IsAlive || errorThread.IsAlive)
                {
                    try { process.StandardOutput.Close(); }
                    catch (Exception) { }
                    try { process.StandardError.Close(); }
                    catch (Exception) { }
                    try { outputThread.Join(1000); }
                    catch (Exception) { }
                    try { errorThread.Join(1000); }
                    catch (Exception) { }
                }
                return new ProcessResult(process.ExitCode, stdout.ToString(), stderr.ToString());
            }
            finally
            {
                try { process.Dispose(); }
                catch (Exception) { }
            }
        }

        private static void Pump(StreamReader reader, StringBuilder buffer, Action<string> onLine)
        {
            char[] chunk = new char[2048];
            StringBuilder line = new StringBuilder();
            bool truncated = false;
            Action flush = delegate
            {
                if (line.Length == 0 && !truncated) return;
                string text = line.ToString();
                if (truncated) text = text + "…";
                line.Length = 0;
                truncated = false;
                AppendCapturedLine(buffer, text);
                if (onLine == null) return;
                try { onLine(text); }
                catch (Exception) { }
            };
            while (true)
            {
                int read;
                try { read = reader.Read(chunk, 0, chunk.Length); }
                catch (IOException) { break; }
                catch (ObjectDisposedException) { break; }
                catch (InvalidOperationException) { break; }
                if (read <= 0) break;
                for (int i = 0; i < read; i++)
                {
                    char character = chunk[i];
                    if (character == '\r' || character == '\n')
                    {
                        flush();
                        continue;
                    }
                    if (line.Length < MaxLineChars) line.Append(character);
                    else truncated = true;
                }
            }
            flush();
        }

        private static void AppendCapturedLine(StringBuilder buffer, string text)
        {
            if (buffer.Length >= MaxCaptureChars) return;
            int remaining = MaxCaptureChars - buffer.Length;
            string newline = Environment.NewLine;
            if (text.Length + newline.Length <= remaining)
            {
                buffer.Append(text);
                buffer.Append(newline);
            }
            else
            {
                int take = Math.Min(text.Length, remaining);
                if (take > 0) buffer.Append(text, 0, take);
            }
        }

        private static void ConfigureEnvironment(ProcessStartInfo startInfo)
        {
            string pathValue = SafeGetEnvironmentVariable("PATH");
            if (string.IsNullOrWhiteSpace(pathValue))
            {
                if (IsWindows)
                {
                    string windir = SafeGetEnvironmentVariable("WINDIR");
                    if (windir.Length == 0) windir = "C:\\Windows";
                    pathValue = Path.Combine(windir, "System32") + ";" + windir;
                }
                else
                {
                    pathValue = "/usr/local/bin:/usr/bin:/bin";
                }
            }
            try
            {
                ClearChildEnvironment(startInfo);
                SetChildEnvironment(startInfo, "PATH", pathValue);
                string[] keep = new string[]
                {
                    "HOME", "TMPDIR", "TEMP", "TMP", "LANG", "LC_ALL", "LC_CTYPE", "TZ",
                    "SystemRoot", "WINDIR", "SystemDrive", "COMSPEC", "PATHEXT",
                    "USERPROFILE", "HOMEDRIVE", "HOMEPATH", "APPDATA", "LOCALAPPDATA", "ProgramData",
                    "ProgramFiles", "ProgramFiles(x86)", "ProgramW6432"
                };
                foreach (string key in keep)
                {
                    string value = SafeGetEnvironmentVariable(key);
                    if (value.Length > 0) SetChildEnvironment(startInfo, key, value);
                }
            }
            catch (Exception)
            {
                try { SetChildEnvironment(startInfo, "PATH", pathValue); }
                catch (Exception) { }
            }
        }

        private static void ClearChildEnvironment(ProcessStartInfo startInfo)
        {
#if NET
            startInfo.Environment.Clear();
#else
            startInfo.EnvironmentVariables.Clear();
#endif
        }

        private static void SetChildEnvironment(ProcessStartInfo startInfo, string key, string value)
        {
#if NET
            startInfo.Environment[key] = value;
#else
            startInfo.EnvironmentVariables[key] = value;
#endif
        }

        private static string BuildArguments(List<string> args)
        {
            StringBuilder builder = new StringBuilder();
            for (int i = 0; i < args.Count; i++)
            {
                if (i > 0) builder.Append(' ');
                if (IsWindows) builder.Append(QuoteWindowsArgument(args[i]));
                else builder.Append(QuoteUnixArgument(args[i]));
            }
            return builder.ToString();
        }

        private static string QuoteWindowsArgument(string argument)
        {
            string value = argument ?? "";
            if (value.Length == 0) return "\"\"";
            bool needsQuotes = false;
            for (int i = 0; i < value.Length; i++)
            {
                char character = value[i];
                if (character == '"' || char.IsWhiteSpace(character))
                {
                    needsQuotes = true;
                    break;
                }
            }
            if (!needsQuotes) return value;
            StringBuilder builder = new StringBuilder();
            builder.Append('"');
            int backslashes = 0;
            for (int i = 0; i < value.Length; i++)
            {
                char character = value[i];
                if (character == '\\')
                {
                    backslashes++;
                }
                else if (character == '"')
                {
                    builder.Append('\\', backslashes * 2 + 1);
                    builder.Append('"');
                    backslashes = 0;
                }
                else
                {
                    if (backslashes > 0)
                    {
                        builder.Append('\\', backslashes);
                        backslashes = 0;
                    }
                    builder.Append(character);
                }
            }
            if (backslashes > 0) builder.Append('\\', backslashes * 2);
            builder.Append('"');
            return builder.ToString();
        }

        private static string QuoteUnixArgument(string argument)
        {
            string value = argument ?? "";
            StringBuilder builder = new StringBuilder(value.Length + 2);
            builder.Append('"');
            for (int i = 0; i < value.Length; i++)
            {
                char character = value[i];
                if (character == '"' || character == '\\') builder.Append('\\');
                builder.Append(character);
            }
            builder.Append('"');
            return builder.ToString();
        }

        private static void KillProcess(Process process)
        {
            try
            {
                if (!process.HasExited)
                {
#if NET
                    process.Kill(true);
#else
                    process.Kill();
#endif
                }
            }
            catch (Exception)
            {
                try
                {
                    if (!process.HasExited) process.Kill();
                }
                catch (Exception) { }
            }
        }

        private static void SafeLog(Action<string> log, string message)
        {
            if (log == null) return;
            try { log(message ?? ""); }
            catch (Exception) { }
        }

        private static string LimitLine(string value, int maxChars)
        {
            if (value == null) return "";
            if (value.Length <= maxChars) return value;
            return value.Substring(0, maxChars) + "…";
        }

        private static string Collapse(string value)
        {
            if (value == null) return "";
            return value.Replace('\r', ' ').Replace('\n', ' ').Trim();
        }

        private static string Summarize(string standardError, string standardOutput, List<string> lines)
        {
            string text = !string.IsNullOrWhiteSpace(standardError) ? standardError : standardOutput;
            if (string.IsNullOrWhiteSpace(text) && lines != null)
                text = string.Join(" | ", lines.ToArray());
            text = Collapse(text);
            if (text.Length > 800) text = text.Substring(text.Length - 800);
            return text.Length == 0 ? "无详细信息" : text;
        }

        private sealed class NameTokens
        {
            public readonly HashSet<string> Words = new HashSet<string>(StringComparer.Ordinal);
            public readonly HashSet<string> Seasons = new HashSet<string>(StringComparer.Ordinal);
            public readonly HashSet<string> Numbers = new HashSet<string>(StringComparer.Ordinal);
        }

        private sealed class MuxTrack
        {
            public readonly int Id;
            public readonly string Type;
            public readonly string Codec;
            public readonly string Language;
            public readonly string TrackName;
            public readonly bool? DefaultTrack;
            public readonly bool? ForcedTrack;

            public MuxTrack(int id, string type, string codec, string language, string trackName, bool? defaultTrack, bool? forcedTrack)
            {
                Id = id;
                Type = type;
                Codec = codec;
                Language = language;
                TrackName = trackName;
                DefaultTrack = defaultTrack;
                ForcedTrack = forcedTrack;
            }
        }

        private sealed class MuxIdentifyInfo
        {
            public readonly List<MuxTrack> Tracks;
            public readonly bool Recognized;
            public readonly bool Supported;
            public readonly string ContainerType;
            public readonly int AttachmentCount;
            public readonly long ChapterEntryCount;
            public readonly List<string> Warnings;
            public readonly List<string> Errors;

            public MuxIdentifyInfo(List<MuxTrack> tracks, bool recognized, bool supported, string containerType, int attachmentCount, long chapterEntryCount, List<string> warnings, List<string> errors)
            {
                Tracks = tracks;
                Recognized = recognized;
                Supported = supported;
                ContainerType = containerType;
                AttachmentCount = attachmentCount;
                ChapterEntryCount = chapterEntryCount;
                Warnings = warnings;
                Errors = errors;
            }
        }

        private sealed class ProcessResult
        {
            public readonly int ExitCode;
            public readonly string StandardOutput;
            public readonly string StandardError;

            public ProcessResult(int exitCode, string standardOutput, string standardError)
            {
                ExitCode = exitCode;
                StandardOutput = standardOutput;
                StandardError = standardError;
            }
        }
    }

    [DataContract]
    internal sealed class MuxIdentifyJson
    {
        [DataMember(Name = "container")]
        public MuxContainerJson Container { get; set; }

        [DataMember(Name = "tracks")]
        public List<MuxTrackJson> Tracks { get; set; }

        [DataMember(Name = "attachments")]
        public List<MuxAttachmentJson> Attachments { get; set; }
    }

    [DataContract]
    internal sealed class MuxContainerJson
    {
        [DataMember(Name = "recognized")]
        public bool? Recognized { get; set; }

        [DataMember(Name = "supported")]
        public bool? Supported { get; set; }

        [DataMember(Name = "type")]
        public string Type { get; set; }
    }

    [DataContract]
    internal sealed class MuxTrackJson
    {
        [DataMember(Name = "id")]
        public int? Id { get; set; }

        [DataMember(Name = "type")]
        public string Type { get; set; }

        [DataMember(Name = "codec")]
        public string Codec { get; set; }

        [DataMember(Name = "properties")]
        public MuxTrackPropertiesJson Properties { get; set; }
    }

    [DataContract]
    internal sealed class MuxTrackPropertiesJson
    {
        [DataMember(Name = "language_ietf")]
        public string LanguageIetf { get; set; }

        [DataMember(Name = "language")]
        public string Language { get; set; }

        [DataMember(Name = "track_name")]
        public string TrackName { get; set; }

        [DataMember(Name = "default_track")]
        public bool? DefaultTrack { get; set; }

        [DataMember(Name = "forced_track")]
        public bool? ForcedTrack { get; set; }
    }

    [DataContract]
    internal sealed class MuxAttachmentJson
    {
    }

    [DataContract]
    internal sealed class MuxWarningsArrayJson
    {
        [DataMember(Name = "warnings")]
        public List<string> Warnings { get; set; }
    }

    [DataContract]
    internal sealed class MuxWarningsStringJson
    {
        [DataMember(Name = "warnings")]
        public string Warnings { get; set; }
    }

    [DataContract]
    internal sealed class MuxErrorsArrayJson
    {
        [DataMember(Name = "errors")]
        public List<string> Errors { get; set; }
    }

    [DataContract]
    internal sealed class MuxErrorsStringJson
    {
        [DataMember(Name = "errors")]
        public string Errors { get; set; }
    }

    [DataContract]
    internal sealed class MuxChaptersArrayJson
    {
        [DataMember(Name = "chapters")]
        public List<MuxChapterJson> Chapters { get; set; }
    }

    [DataContract]
    internal sealed class MuxChapterJson
    {
        [DataMember(Name = "num_entries")]
        public long? NumEntries { get; set; }
    }

    [DataContract]
    internal sealed class MuxChaptersObjectJson
    {
        [DataMember(Name = "chapters")]
        public MuxChapterJson Chapters { get; set; }
    }

    [DataContract]
    internal sealed class MuxChaptersNumberJson
    {
        [DataMember(Name = "chapters")]
        public long? Chapters { get; set; }
    }
}
