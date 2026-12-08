using System.Text;
using OmniPad.Core.Model;
using OmniPad.Core.Serialization;

namespace OmniPad.Core.Export;

public static class PlainTextExporter
{
    public static string ExportCleanMarkdown(OpadDocument document) =>
        OpadSerializer.Serialize(document, cleanMarkdownOnly: true);

    public static string ExportPlainText(OpadDocument document)
    {
        var sb = new StringBuilder();
        RenderBlocks(document.Blocks, sb, indentLevel: 0);
        return sb.ToString().TrimEnd() + "\n";
    }

    private static void RenderBlocks(IEnumerable<OpadBlock> blocks, StringBuilder sb, int indentLevel)
    {
        string indent = new(' ', indentLevel * 2);
        bool first = true;
        foreach (var block in blocks)
        {
            if (!first) sb.AppendLine();
            first = false;

            switch (block)
            {
                case HeadingBlock h:
                    sb.Append(indent).AppendLine(InlineNormalizer.ExtractPlainText(h.Inlines));
                    break;
                case ParagraphBlock p:
                    sb.Append(indent).AppendLine(InlineNormalizer.ExtractPlainText(p.Inlines));
                    break;
                case BulletListBlock bl:
                    RenderListItems(bl.Items, ordered: false, 1, indentLevel, sb);
                    break;
                case OrderedListBlock ol:
                    RenderListItems(ol.Items, ordered: true, ol.StartNumber, indentLevel, sb);
                    break;
                case TaskListBlock tl:
                    foreach (var item in tl.Items)
                    {
                        sb.Append(indent)
                          .Append(item.IsChecked ? "[x] " : "[ ] ")
                          .AppendLine(InlineNormalizer.ExtractPlainText(item.Inlines));
                    }
                    break;
                case CodeBlock cb:
                    sb.AppendLine(cb.Code);
                    break;
                case QuoteBlock qb:
                    RenderBlocks(qb.Blocks, sb, indentLevel + 1);
                    break;
                case CalloutBlock co:
                    string title = string.IsNullOrWhiteSpace(co.Title)
                        ? co.Kind.ToDefaultCzechTitle()
                        : co.Title;
                    sb.Append(indent).Append('[').Append(title).AppendLine("]");
                    RenderBlocks(co.Blocks, sb, indentLevel + 1);
                    break;
                case DividerBlock:
                    sb.Append(indent).AppendLine("----------------------------------------");
                    break;
                case TableBlock tb:
                    foreach (var row in tb.Rows)
                    {
                        sb.Append(indent)
                          .AppendLine(string.Join(" | ", row.Select(InlineNormalizer.ExtractPlainText)));
                    }
                    break;
            }
        }
    }

    private static void RenderListItems(List<ListItem> items, bool ordered, int start, int indentLevel, StringBuilder sb)
    {
        string indent = new(' ', indentLevel * 2);
        int n = start;
        foreach (var item in items)
        {
            sb.Append(indent)
              .Append(ordered ? $"{n++}. " : "- ")
              .AppendLine(InlineNormalizer.ExtractPlainText(item.Inlines));
            if (item.Children is { Count: > 0 })
                RenderBlocks(item.Children, sb, indentLevel + 1);
        }
    }
}
