using System.Text.RegularExpressions;

namespace OmniPad.Core.Serialization;

/// <summary>
/// Scores plain-text clipboard content to decide whether it contains Markdown / .opad markup
/// (e.g. copied from ChatGPT, Claude, Gemini, or GitHub) vs ordinary plain prose.
/// </summary>
public static partial class MarkdownHeuristics
{
    public const int DefaultThreshold = 3;

    public static bool LooksLikeMarkdown(string? text, int threshold = DefaultThreshold) =>
        Score(text) >= threshold;

    public static int Score(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return 0;

        string normalized = text.Replace("\r\n", "\n");
        int score = 0;

        // Strong unambiguous signals
        if (FrontmatterRegex().IsMatch(normalized)) score += 5;
        if (CalloutRegex().IsMatch(normalized)) score += 5;
        if (FencedCodeRegex().IsMatch(normalized)) score += 4;
        if (TaskListRegex().IsMatch(normalized)) score += 4;
        if (MicroHtmlRegex().IsMatch(normalized)) score += 4;
        if (TableSeparatorRegex().IsMatch(normalized)) score += 4;

        // Headings (ATX # .. ####)
        int headings = HeadingRegex().Matches(normalized).Count;
        if (headings >= 1) score += 3;
        if (headings >= 2) score += 2;

        // Inline emphasis & links
        if (BoldRegex().IsMatch(normalized)) score += 2;
        if (MarkdownLinkRegex().IsMatch(normalized)) score += 3;
        if (InlineCodeRegex().IsMatch(normalized)) score += 2;
        if (StrikethroughRegex().IsMatch(normalized)) score += 2;
        if (HighlightShorthandRegex().IsMatch(normalized)) score += 3;

        // Lists (require >= 2 items to avoid false positives on a single hyphen in an email)
        int bulletLines = BulletListRegex().Matches(normalized).Count;
        if (bulletLines >= 2) score += 2;
        if (bulletLines >= 4) score += 1;

        int orderedLines = OrderedListRegex().Matches(normalized).Count;
        if (orderedLines >= 2) score += 2;

        if (BlockquoteRegex().IsMatch(normalized)) score += 2;

        return score;
    }

    [GeneratedRegex(@"^---\n[A-Za-z0-9_-]+:\s*.+\n", RegexOptions.Multiline)]
    private static partial Regex FrontmatterRegex();

    [GeneratedRegex(@"^>\s*\[!(NOTE|INFO|TIP|WARNING|IMPORTANT|CAUTION)\]", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex CalloutRegex();

    [GeneratedRegex(@"^```[A-Za-z0-9_+#-]*\s*$", RegexOptions.Multiline)]
    private static partial Regex FencedCodeRegex();

    [GeneratedRegex(@"^\s*[-*]\s+\[[ xX]\]\s+", RegexOptions.Multiline)]
    private static partial Regex TaskListRegex();

    [GeneratedRegex(@"<(mark|u|span\s+data-color=)\b", RegexOptions.IgnoreCase)]
    private static partial Regex MicroHtmlRegex();

    [GeneratedRegex(@"^\|?\s*:?-{2,}:?\s*\|", RegexOptions.Multiline)]
    private static partial Regex TableSeparatorRegex();

    [GeneratedRegex(@"^#{1,4}\s+\S", RegexOptions.Multiline)]
    private static partial Regex HeadingRegex();

    [GeneratedRegex(@"\*\*[^\s*][^*]*?\*\*")]
    private static partial Regex BoldRegex();

    [GeneratedRegex(@"\[[^\]]+\]\(https?://[^\s)]+\)")]
    private static partial Regex MarkdownLinkRegex();

    [GeneratedRegex(@"`[^`\n]+`")]
    private static partial Regex InlineCodeRegex();

    [GeneratedRegex(@"~~[^\s~][^~]*?~~")]
    private static partial Regex StrikethroughRegex();

    [GeneratedRegex(@"==[^\s=][^=]*?==")]
    private static partial Regex HighlightShorthandRegex();

    [GeneratedRegex(@"^\s*[-*]\s+\S", RegexOptions.Multiline)]
    private static partial Regex BulletListRegex();

    [GeneratedRegex(@"^\s*\d+\.\s+\S", RegexOptions.Multiline)]
    private static partial Regex OrderedListRegex();

    [GeneratedRegex(@"^>\s+\S", RegexOptions.Multiline)]
    private static partial Regex BlockquoteRegex();
}
