using System.Text.RegularExpressions;

namespace VoiceDeskStudio;

public static class TranscriptProcessor
{
    public static string Apply(string text, IEnumerable<string> dictionary, bool removeFillers, bool normalizePunctuation)
    {
        text = text.Trim();
        foreach (var line in dictionary)
        {
            var parts = line.Split("=>", 2, StringSplitOptions.TrimEntries);
            if (parts.Length != 2 || parts[0].Length == 0) continue;
            var pattern = @"(?<![\p{L}\p{M}\p{N}_])" + Regex.Escape(parts[0]) + @"(?![\p{L}\p{M}\p{N}_])";
            text = Regex.Replace(text, pattern, _ => parts[1], RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
                TimeSpan.FromSeconds(1));
        }
        if (removeFillers)
            text = Regex.Replace(text, @"(?<![\p{L}\p{M}\p{N}_])(ээ+|эм+|ну|как бы|в общем)(?![\p{L}\p{M}\p{N}_])[, ]*", "",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        if (normalizePunctuation)
            text = Regex.Replace(text, @"\s+([,.;:!?])", "$1").Trim();
        text = Regex.Replace(text, @"\s+", " ").Trim();
        return Regex.Replace(text, @"(^|[.!?]\s+)(\p{Ll})",
            m => m.Groups[1].Value + m.Groups[2].Value.ToUpperInvariant());
    }
}
