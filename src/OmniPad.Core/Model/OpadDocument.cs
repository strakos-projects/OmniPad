using System.Text;

namespace OmniPad.Core.Model;

public sealed class DocumentMetadata
{
    public int? FormatVersion { get; set; }
    public string? Title { get; set; }
    public List<string> Tags { get; set; } = [];
    public Dictionary<string, string> ExtraProperties { get; set; } = new(StringComparer.Ordinal);

    public bool HasAnyData =>
        FormatVersion.HasValue ||
        !string.IsNullOrWhiteSpace(Title) ||
        Tags.Count > 0 ||
        ExtraProperties.Count > 0;
}

public sealed record HeadingInfo(int Level, string Text, int BlockIndex);

public sealed class OpadDocument
{
    public DocumentMetadata Metadata { get; set; } = new();
    public List<OpadBlock> Blocks { get; set; } = [];

    public static OpadDocument CreateEmpty() => new()
    {
        Blocks = [new ParagraphBlock([])]
    };

    public List<HeadingInfo> GetHeadings()
    {
        var headings = new List<HeadingInfo>();
        for (int i = 0; i < Blocks.Count; i++)
        {
            if (Blocks[i] is HeadingBlock h)
            {
                var text = InlineNormalizer.ExtractPlainText(h.Inlines).Trim();
                if (!string.IsNullOrEmpty(text))
                    headings.Add(new HeadingInfo(h.Level, text, i));
            }
        }
        return headings;
    }

    public string? InferTitle()
    {
        if (!string.IsNullOrWhiteSpace(Metadata.Title))
            return Metadata.Title.Trim();

        foreach (var block in Blocks)
        {
            if (block is HeadingBlock h)
            {
                var t = InlineNormalizer.ExtractPlainText(h.Inlines).Trim();
                if (!string.IsNullOrEmpty(t))
                    return t;
            }
        }

        foreach (var block in Blocks)
        {
            if (block is ParagraphBlock p)
            {
                var t = InlineNormalizer.ExtractPlainText(p.Inlines).Trim();
                if (!string.IsNullOrEmpty(t))
                    return t.Length > 48 ? t[..48].TrimEnd() + "…" : t;
            }
        }

        return null;
    }

    public int GetWordCount()
    {
        var sb = new StringBuilder();
        CollectText(Blocks, sb);
        int words = 0;
        bool inWord = false;
        for (int i = 0; i < sb.Length; i++)
        {
            if (char.IsWhiteSpace(sb[i]))
            {
                inWord = false;
            }
            else if (!inWord)
            {
                inWord = true;
                words++;
            }
        }
        return words;
    }

    private static void CollectText(IEnumerable<OpadBlock> blocks, StringBuilder sb)
    {
        foreach (var block in blocks)
        {
            switch (block)
            {
                case ParagraphBlock p:
                    sb.AppendLine(InlineNormalizer.ExtractPlainText(p.Inlines));
                    break;
                case HeadingBlock h:
                    sb.AppendLine(InlineNormalizer.ExtractPlainText(h.Inlines));
                    break;
                case BulletListBlock bl:
                    CollectListItems(bl.Items, sb);
                    break;
                case OrderedListBlock ol:
                    CollectListItems(ol.Items, sb);
                    break;
                case TaskListBlock tl:
                    foreach (var item in tl.Items)
                        sb.AppendLine(InlineNormalizer.ExtractPlainText(item.Inlines));
                    break;
                case CodeBlock cb:
                    sb.AppendLine(cb.Code);
                    break;
                case QuoteBlock qb:
                    CollectText(qb.Blocks, sb);
                    break;
                case CalloutBlock co:
                    if (!string.IsNullOrWhiteSpace(co.Title))
                        sb.AppendLine(co.Title);
                    CollectText(co.Blocks, sb);
                    break;
                case TableBlock tb:
                    foreach (var row in tb.Rows)
                        foreach (var cell in row)
                            sb.Append(InlineNormalizer.ExtractPlainText(cell)).Append(' ');
                    sb.AppendLine();
                    break;
            }
        }
    }

    private static void CollectListItems(IEnumerable<ListItem> items, StringBuilder sb)
    {
        foreach (var item in items)
        {
            sb.AppendLine(InlineNormalizer.ExtractPlainText(item.Inlines));
            if (item.Children is { Count: > 0 })
                CollectText(item.Children, sb);
        }
    }
}
