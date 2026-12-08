namespace OmniPad.Core.Model;

[Flags]
public enum InlineMarks
{
    None = 0,
    Bold = 1 << 0,
    Italic = 1 << 1,
    Underline = 1 << 2,
    Strikethrough = 1 << 3,
    Code = 1 << 4
}

public abstract record OpadInline;

public sealed record TextRun(
    string Text,
    InlineMarks Marks = InlineMarks.None,
    SemanticColor? TextColor = null,
    SemanticColor? HighlightColor = null,
    string? LinkUrl = null
) : OpadInline
{
    public bool HasSameStyleAs(TextRun other) =>
        Marks == other.Marks &&
        TextColor == other.TextColor &&
        HighlightColor == other.HighlightColor &&
        string.Equals(LinkUrl, other.LinkUrl, StringComparison.Ordinal);
}

public sealed record LineBreakInline : OpadInline
{
    public static readonly LineBreakInline Instance = new();
}

public static class InlineNormalizer
{
    public static List<OpadInline> Coalesce(IEnumerable<OpadInline> inlines)
    {
        var result = new List<OpadInline>();
        foreach (var inline in inlines)
        {
            if (inline is TextRun run)
            {
                if (string.IsNullOrEmpty(run.Text))
                    continue;

                if (result.Count > 0 && result[^1] is TextRun prev && prev.HasSameStyleAs(run))
                {
                    result[^1] = prev with { Text = prev.Text + run.Text };
                }
                else
                {
                    result.Add(run);
                }
            }
            else
            {
                result.Add(inline);
            }
        }
        return result;
    }

    public static string ExtractPlainText(IEnumerable<OpadInline> inlines)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var inline in inlines)
        {
            switch (inline)
            {
                case TextRun r:
                    sb.Append(r.Text);
                    break;
                case LineBreakInline:
                    sb.Append('\n');
                    break;
            }
        }
        return sb.ToString();
    }
}
