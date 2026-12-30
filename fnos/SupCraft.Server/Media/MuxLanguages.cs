using System.Text;

namespace SupCraft.Server;

public sealed record MuxLanguageOption(string Code, string TrackName);

public static class MuxLanguages
{
    const int MaxLanguageLength = 35;
    const string DefaultCode = "zh-Hans";

    static readonly (string Code, string Name)[] Known =
    [
        ("zh-Hans", "简体中文"),
        ("zh-Hant", "繁體中文"),
        ("zh", "中文"),
        ("yue", "粤语"),
        ("en", "英语"),
        ("ja", "日语"),
        ("ko", "韩语"),
        ("fr", "法语"),
        ("de", "德语"),
        ("es", "西班牙语"),
        ("it", "意大利语"),
        ("ru", "俄语"),
        ("pt", "葡萄牙语"),
        ("th", "泰语"),
        ("ar", "阿拉伯语"),
        ("und", "未指定")
    ];

    public static MuxLanguageOption Resolve(string? value)
    {
        if (value == null) return KnownOption(DefaultCode);
        if (value.Length == 0 || value.Length > MaxLanguageLength || !IsAllowedCharacters(value))
            throw Invalid();
        foreach (var item in Known)
        {
            if (string.Equals(item.Code, value, StringComparison.OrdinalIgnoreCase))
                return new MuxLanguageOption(item.Code, item.Name);
        }
        string normalized = NormalizeBcp47(value) ?? throw Invalid();
        return new MuxLanguageOption(normalized, normalized);
    }

    static MuxLanguageOption KnownOption(string code)
    {
        foreach (var item in Known)
        {
            if (string.Equals(item.Code, code, StringComparison.Ordinal))
                return new MuxLanguageOption(item.Code, item.Name);
        }
        return new MuxLanguageOption(code, code);
    }

    static ApiException Invalid() =>
        new("mux_language_invalid", "封装语言无效：请选择受支持的语言或填写标准化 BCP47 代码。", "muxLanguage");

    static bool IsAllowedCharacters(string value)
    {
        foreach (char character in value)
        {
            bool allowed = (character >= 'a' && character <= 'z')
                || (character >= 'A' && character <= 'Z')
                || (character >= '0' && character <= '9')
                || character == '-';
            if (!allowed) return false;
        }
        return true;
    }

    static string? NormalizeBcp47(string value)
    {
        string[] parts = value.Split('-');
        if (parts.Length == 0) return null;
        string primary = parts[0];
        if (primary.Length is < 2 or > 8 || !IsAsciiLetters(primary)) return null;
        var builder = new StringBuilder(value.Length);
        builder.Append(primary.ToLowerInvariant());
        for (int i = 1; i < parts.Length; i++)
        {
            string part = parts[i];
            if (part.Length is < 1 or > 8 || !IsAsciiAlphaNumeric(part)) return null;
            string normalized;
            if (part.Length == 4 && IsAsciiLetters(part))
                normalized = char.ToUpperInvariant(part[0]) + part[1..].ToLowerInvariant();
            else if (part.Length == 2 && IsAsciiLetters(part))
                normalized = part.ToUpperInvariant();
            else
                normalized = part.ToLowerInvariant();
            builder.Append('-').Append(normalized);
        }
        return builder.ToString();
    }

    static bool IsAsciiLetters(string value)
    {
        foreach (char character in value)
        {
            if (!((character >= 'a' && character <= 'z') || (character >= 'A' && character <= 'Z'))) return false;
        }
        return true;
    }

    static bool IsAsciiAlphaNumeric(string value)
    {
        foreach (char character in value)
        {
            bool allowed = (character >= 'a' && character <= 'z')
                || (character >= 'A' && character <= 'Z')
                || (character >= '0' && character <= '9');
            if (!allowed) return false;
        }
        return true;
    }
}
