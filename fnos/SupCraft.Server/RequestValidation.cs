namespace SupCraft.Server;

public static class RequestValidation
{
    public static void ValidateFontReplacements(IDictionary<string, string>? replacements)
    {
        if (replacements == null) return;
        var aliases = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pair in replacements)
        {
            string key = SupCraft.Core.AssFontDocument.Key(pair.Key);
            if (string.IsNullOrWhiteSpace(key) || !aliases.Add(key))
                throw new ApiException("font_replacement_invalid", "替换字体别名不能为空或重复。", "fontReplacements");
            string? value = pair.Value;
            if (string.IsNullOrWhiteSpace(value) || value.Trim().TrimStart('@').Length == 0)
                throw new ApiException("font_replacement_invalid", "替换字体名称不能为空。", "fontReplacements");
            foreach (char character in value)
            {
                if (char.IsControl(character) || character is '{' or '}' or '\\' or ',' or '\u2028' or '\u2029')
                    throw new ApiException("font_replacement_invalid", "替换字体名称包含 ASS 控制字符或非法字符。", "fontReplacements");
            }
        }
    }
}
