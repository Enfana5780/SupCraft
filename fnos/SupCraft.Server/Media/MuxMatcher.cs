using System.Text;
using System.Text.RegularExpressions;

namespace SupCraft.Server;

public static class MuxMatcher
{
    static readonly Regex SeasonEpisode = new(@"s(\d+)[\s._-]*e(\d+)", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    static readonly Regex ChineseEpisode = new(@"第(\d+)[集话話]", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    static readonly Regex EpisodeSuffix = new(@"(\d+)[集话話]", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    static readonly Regex EpisodeMarker = new(@"(?<![a-z0-9])(?:ep|e)(\d+)(?![a-z0-9])", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    static readonly Regex SeasonMarker = new(@"(?<![a-z0-9])s(\d+)(?![a-z0-9])", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    static readonly Regex IgnoredPhrase = new(@"(?<![a-z0-9])(?:[hx][ ._-]?(?:264|265)|web[ ._-]?dl|blu[ ._-]?ray|bd[ ._-]?rip|true[ ._-]?hd)(?![a-z0-9])", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    static readonly Regex GenericToken = new(@"[\p{L}\p{Nd}]+", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    static readonly Regex AlnumParts = new(@"\p{L}+|\p{Nd}+", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    static readonly Regex IgnoredCode = new(@"^(?:ma\d+p|\d{3,4}p|\d+bit)$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    static readonly HashSet<string> IgnoredWords = new(StringComparer.Ordinal)
    {
        "jpsc", "jptc", "chs", "cht", "sc", "tc", "zh", "hans", "hant",
        "sup", "mkv", "ass", "srt",
        "flac", "aac", "ac3", "eac3", "dts", "truehd", "atmos", "ddp", "opus", "mp3", "vorbis", "lpcm", "pcm",
        "hevc", "avc", "x264", "x265", "h264", "h265", "xvid", "divx", "vp9", "av1",
        "bdrip", "bluray", "web", "webdl", "dl", "webrip", "hdtv", "dvdrip", "hdrip", "remux",
        "no", "the", "and", "season", "episode",
        "hdr", "hdr10", "sdr"
    };

    sealed class NameTokens
    {
        public HashSet<string> Words { get; } = new(StringComparer.Ordinal);
        public HashSet<string> Seasons { get; } = new(StringComparer.Ordinal);
        public HashSet<string> Numbers { get; } = new(StringComparer.Ordinal);
    }

    public static IReadOnlyList<MuxMatchRow> Match(IReadOnlyList<SourceFile> videos, IReadOnlyList<SourceFile> subtitles)
    {
        int videoCount = videos.Count;
        int subtitleCount = subtitles.Count;
        var videoStems = videos.Select(Stem).ToArray();
        var subtitleStems = subtitles.Select(Stem).ToArray();
        var exactCandidates = new List<int>[videoCount];
        for (int i = 0; i < videoCount; i++)
        {
            exactCandidates[i] = [];
            for (int j = 0; j < subtitleCount; j++)
            {
                if (string.Equals(videoStems[i], subtitleStems[j], StringComparison.OrdinalIgnoreCase))
                    exactCandidates[i].Add(j);
            }
        }

        var subtitleTokens = subtitles.Select(file => Tokenize(Stem(file))).ToArray();
        var videoTokens = new NameTokens?[videoCount];
        var keywordCandidates = new List<int>[videoCount];
        for (int i = 0; i < videoCount; i++)
        {
            keywordCandidates[i] = [];
            if (exactCandidates[i].Count > 0) continue;
            videoTokens[i] = Tokenize(videoStems[i]);
            for (int j = 0; j < subtitleCount; j++)
            {
                if (KeywordMatch(videoTokens[i]!, subtitleTokens[j]))
                    keywordCandidates[i].Add(j);
            }
        }

        var exactClaimed = new bool[subtitleCount];
        var exactSelectedCount = new int[subtitleCount];
        for (int i = 0; i < videoCount; i++)
        {
            foreach (int j in exactCandidates[i]) exactClaimed[j] = true;
            if (exactCandidates[i].Count == 1)
                exactSelectedCount[exactCandidates[i][0]]++;
        }

        var keywordOccurrences = new int[subtitleCount];
        for (int i = 0; i < videoCount; i++)
        {
            foreach (int j in keywordCandidates[i])
                keywordOccurrences[j]++;
        }

        var rows = new List<MuxMatchRow>(videoCount);
        for (int i = 0; i < videoCount; i++)
        {
            var video = videos[i];
            if (exactCandidates[i].Count > 0)
            {
                var candidates = exactCandidates[i].Select(j => subtitles[j].Path).ToList();
                if (exactCandidates[i].Count == 1 && exactSelectedCount[exactCandidates[i][0]] == 1)
                    rows.Add(new MuxMatchRow(video, subtitles[exactCandidates[i][0]].Path, "exact", candidates));
                else
                    rows.Add(new MuxMatchRow(video, null, "ambiguous", candidates));
                continue;
            }

            var keyword = keywordCandidates[i];
            if (keyword.Count == 0)
            {
                rows.Add(new MuxMatchRow(video, null, "none", []));
            }
            else if (keyword.Count > 1)
            {
                rows.Add(new MuxMatchRow(video, null, "ambiguous", keyword.Select(j => subtitles[j].Path).ToList()));
            }
            else
            {
                int j = keyword[0];
                string path = subtitles[j].Path;
                if (exactClaimed[j] || keywordOccurrences[j] > 1)
                    rows.Add(new MuxMatchRow(video, null, "ambiguous", [path]));
                else
                    rows.Add(new MuxMatchRow(video, path, "keyword", [path]));
            }
        }
        return rows;
    }

    static string Stem(SourceFile file)
    {
        string name = string.IsNullOrWhiteSpace(file.Name) ? Path.GetFileName(file.Path) : file.Name;
        return Path.GetFileNameWithoutExtension(name);
    }

    static bool KeywordMatch(NameTokens video, NameTokens subtitle)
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

    static NameTokens Tokenize(string text)
    {
        var tokens = new NameTokens();
        string work = text.ToLowerInvariant();

        void Apply(Regex regex, Action<Match>? handle)
        {
            var matches = regex.Matches(work);
            if (matches.Count == 0) return;
            char[] chars = work.ToCharArray();
            foreach (Match match in matches)
            {
                handle?.Invoke(match);
                for (int i = match.Index; i < match.Index + match.Length; i++) chars[i] = ' ';
            }
            work = new string(chars);
        }

        Apply(SeasonEpisode, match =>
        {
            tokens.Seasons.Add(NormalizeNumber(match.Groups[1].Value));
            tokens.Numbers.Add(NormalizeNumber(match.Groups[2].Value));
        });
        Apply(ChineseEpisode, match => tokens.Numbers.Add(NormalizeNumber(match.Groups[1].Value)));
        Apply(EpisodeSuffix, match => tokens.Numbers.Add(NormalizeNumber(match.Groups[1].Value)));
        Apply(EpisodeMarker, match => tokens.Numbers.Add(NormalizeNumber(match.Groups[1].Value)));
        Apply(SeasonMarker, match => tokens.Seasons.Add(NormalizeNumber(match.Groups[1].Value)));
        Apply(IgnoredPhrase, null);

        foreach (Match tokenMatch in GenericToken.Matches(work))
        {
            string token = tokenMatch.Value;
            if (IgnoredWords.Contains(token) || IgnoredCode.IsMatch(token)) continue;
            foreach (Match part in AlnumParts.Matches(token))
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

    static string NormalizeNumber(string value)
    {
        var builder = new StringBuilder(value.Length);
        bool started = false;
        foreach (char character in value)
        {
            double numeric = char.GetNumericValue(character);
            int digit = numeric >= 0 && numeric <= 9 ? (int)numeric : 0;
            if (digit == 0 && !started) continue;
            started = true;
            builder.Append((char)('0' + digit));
        }
        return builder.Length == 0 ? "0" : builder.ToString();
    }
}
