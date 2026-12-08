using System.Text;
using OmniPad.Core.Model;

namespace OmniPad.Core.Serialization;

public static class OpadSerializer
{
    public static string Serialize(OpadDocument document, bool cleanMarkdownOnly = false)
    {
        var sb = new StringBuilder();

        if (!cleanMarkdownOnly)
            FrontmatterParser.Serialize(document.Metadata, sb);

        SerializeBlocks(document.Blocks, sb, cleanMarkdownOnly);

        return sb.ToString().TrimEnd() + "\n";
    }

    private static void SerializeBlocks(List<OpadBlock> blocks, StringBuilder sb, bool cleanMarkdownOnly)
    {
        for (int i = 0; i < blocks.Count; i++)
        {
            if (i > 0)
                sb.AppendLine();

            SerializeBlock(blocks[i], sb, cleanMarkdownOnly);
        }
    }

    private static void SerializeBlock(OpadBlock block, StringBuilder sb, bool cleanMarkdownOnly)
    {
        switch (block)
        {
            case HeadingBlock h:
                int level = Math.Clamp(h.Level, 1, 4);
                sb.Append('#', level).Append(' ');
                SerializeInlines(h.Inlines, sb, cleanMarkdownOnly);
                sb.AppendLine();
                break;

            case ParagraphBlock p:
                SerializeInlines(p.Inlines, sb, cleanMarkdownOnly);
                sb.AppendLine();
                break;

            case BulletListBlock bl:
                SerializeBulletItems(bl.Items, 0, sb, cleanMarkdownOnly);
                break;

            case OrderedListBlock ol:
                SerializeOrderedItems(ol.Items, ol.StartNumber, 0, sb, cleanMarkdownOnly);
                break;

            case TaskListBlock tl:
                foreach (var item in tl.Items)
                {
                    sb.Append(item.IsChecked ? "- [x] " : "- [ ] ");
                    SerializeInlines(item.Inlines, sb, cleanMarkdownOnly);
                    sb.AppendLine();
                }
                break;

            case CodeBlock cb:
                int fenceLen = ComputeSafeFenceLength(cb.Code);
                sb.Append('`', fenceLen);
                if (!string.IsNullOrWhiteSpace(cb.Language))
                    sb.Append(cb.Language.Trim());
                sb.AppendLine();
                if (!string.IsNullOrEmpty(cb.Code))
                {
                    sb.Append(cb.Code.Replace("\r\n", "\n"));
                    if (!cb.Code.EndsWith('\n'))
                        sb.AppendLine();
                }
                sb.Append('`', fenceLen).AppendLine();
                break;

            case QuoteBlock qb:
                var quoteInner = new StringBuilder();
                SerializeBlocks(qb.Blocks, quoteInner, cleanMarkdownOnly);
                foreach (var line in SplitNormalizedLines(quoteInner.ToString()))
                {
                    sb.Append(string.IsNullOrEmpty(line) ? ">" : "> " + line).AppendLine();
                }
                break;

            case CalloutBlock co:
                sb.Append("> [!").Append(co.Kind.ToAlertTag()).Append(']');
                if (!string.IsNullOrWhiteSpace(co.Title))
                    sb.Append(' ').Append(co.Title.Trim());
                sb.AppendLine();

                var calloutInner = new StringBuilder();
                SerializeBlocks(co.Blocks, calloutInner, cleanMarkdownOnly);
                foreach (var line in SplitNormalizedLines(calloutInner.ToString()))
                {
                    sb.Append(string.IsNullOrEmpty(line) ? ">" : "> " + line).AppendLine();
                }
                break;

            case DividerBlock:
                sb.AppendLine("---");
                break;

            case TableBlock tb:
                SerializeTable(tb, sb, cleanMarkdownOnly);
                break;
        }
    }

    private static void SerializeBulletItems(List<ListItem> items, int depth, StringBuilder sb, bool cleanMarkdownOnly)
    {
        string indent = new(' ', depth * 2);
        foreach (var item in items)
        {
            sb.Append(indent).Append("- ");
            SerializeInlines(item.Inlines, sb, cleanMarkdownOnly);
            sb.AppendLine();

            if (item.Children is { Count: > 0 })
                SerializeNestedLists(item.Children, depth + 1, sb, cleanMarkdownOnly);
        }
    }

    private static void SerializeOrderedItems(List<ListItem> items, int startNumber, int depth, StringBuilder sb, bool cleanMarkdownOnly)
    {
        string indent = new(' ', depth * 2);
        int num = startNumber;
        foreach (var item in items)
        {
            sb.Append(indent).Append(num++).Append(". ");
            SerializeInlines(item.Inlines, sb, cleanMarkdownOnly);
            sb.AppendLine();

            if (item.Children is { Count: > 0 })
                SerializeNestedLists(item.Children, depth + 1, sb, cleanMarkdownOnly);
        }
    }

    private static void SerializeNestedLists(List<OpadBlock> children, int depth, StringBuilder sb, bool cleanMarkdownOnly)
    {
        foreach (var child in children)
        {
            switch (child)
            {
                case BulletListBlock bl:
                    SerializeBulletItems(bl.Items, depth, sb, cleanMarkdownOnly);
                    break;
                case OrderedListBlock ol:
                    SerializeOrderedItems(ol.Items, ol.StartNumber, depth, sb, cleanMarkdownOnly);
                    break;
            }
        }
    }

    private static void SerializeTable(TableBlock tb, StringBuilder sb, bool cleanMarkdownOnly)
    {
        if (tb.Rows.Count == 0)
            return;

        int cols = Math.Max(tb.Alignments.Count, tb.Rows.Max(r => r.Count));
        if (cols == 0) return;

        void WriteRow(List<List<OpadInline>> row)
        {
            sb.Append('|');
            for (int c = 0; c < cols; c++)
            {
                sb.Append(' ');
                if (c < row.Count)
                {
                    var cellSb = new StringBuilder();
                    SerializeInlines(row[c], cellSb, cleanMarkdownOnly);
                    sb.Append(cellSb.ToString().Replace("|", "\\|").Replace("\n", "<br>"));
                }
                sb.Append(" |");
            }
            sb.AppendLine();
        }

        WriteRow(tb.Rows[0]);

        sb.Append('|');
        for (int c = 0; c < cols; c++)
        {
            var align = c < tb.Alignments.Count ? tb.Alignments[c] : TableAlignment.None;
            sb.Append(align switch
            {
                TableAlignment.Left => " :--- |",
                TableAlignment.Center => " :---: |",
                TableAlignment.Right => " ---: |",
                _ => " --- |"
            });
        }
        sb.AppendLine();

        for (int r = 1; r < tb.Rows.Count; r++)
            WriteRow(tb.Rows[r]);
    }

    public static void SerializeInlines(IEnumerable<OpadInline> inlines, StringBuilder sb, bool cleanMarkdownOnly = false)
    {
        var normalized = InlineNormalizer.Coalesce(inlines);
        foreach (var inline in normalized)
        {
            switch (inline)
            {
                case LineBreakInline:
                    sb.Append(cleanMarkdownOnly ? "  \n" : "<br>");
                    break;

                case TextRun run:
                    SerializeTextRun(run, sb, cleanMarkdownOnly);
                    break;
            }
        }
    }

    private static void SerializeTextRun(TextRun run, StringBuilder sb, bool cleanMarkdownOnly)
    {
        string text = run.Text;
        if (string.IsNullOrEmpty(text))
            return;

        bool hasLink = !string.IsNullOrWhiteSpace(run.LinkUrl);
        bool hasTextColor = !cleanMarkdownOnly && run.TextColor.HasValue;
        bool hasHighlight = !cleanMarkdownOnly && run.HighlightColor.HasValue;
        bool hasUnderline = !cleanMarkdownOnly && run.Marks.HasFlag(InlineMarks.Underline);
        bool hasStrike = run.Marks.HasFlag(InlineMarks.Strikethrough);
        bool hasBold = run.Marks.HasFlag(InlineMarks.Bold);
        bool hasItalic = run.Marks.HasFlag(InlineMarks.Italic);
        bool hasCode = run.Marks.HasFlag(InlineMarks.Code);

        // Preserve leading/trailing whitespace outside emphasis markers so Markdown parsers accept them
        string leadingWs = "";
        string trailingWs = "";
        string core = text;

        if (!hasCode && (hasBold || hasItalic || hasStrike))
        {
            int leadCount = 0;
            while (leadCount < core.Length && char.IsWhiteSpace(core[leadCount])) leadCount++;
            int trailCount = 0;
            while (trailCount < core.Length - leadCount && char.IsWhiteSpace(core[core.Length - 1 - trailCount])) trailCount++;

            if (leadCount + trailCount < core.Length)
            {
                leadingWs = core[..leadCount];
                trailingWs = trailCount > 0 ? core[^trailCount..] : "";
                core = core[leadCount..(core.Length - trailCount)];
            }
        }

        sb.Append(leadingWs);

        // Deterministic outer-to-inner wrapper order:
        // Link -> <span data-color> -> <mark> -> <u> -> ~~ -> ** -> * -> `code`
        if (hasLink) sb.Append('[');
        if (hasTextColor) sb.Append("<span data-color=\"").Append(run.TextColor!.Value.ToCanonicalName()).Append("\">");
        if (hasHighlight)
        {
            if (run.HighlightColor!.Value == SemanticColor.Yellow)
                sb.Append("<mark>");
            else
                sb.Append("<mark data-color=\"").Append(run.HighlightColor.Value.ToCanonicalName()).Append("\">");
        }
        if (hasUnderline) sb.Append("<u>");
        if (hasStrike) sb.Append("~~");
        if (hasBold) sb.Append("**");
        if (hasItalic) sb.Append('*');

        if (hasCode)
        {
            int ticks = ComputeSafeInlineCodeTicks(core);
            sb.Append('`', ticks);
            bool pad = core.StartsWith('`') || core.EndsWith('`');
            if (pad) sb.Append(' ');
            sb.Append(core);
            if (pad) sb.Append(' ');
            sb.Append('`', ticks);
        }
        else
        {
            sb.Append(EscapeMarkdownInline(core));
        }

        if (hasItalic) sb.Append('*');
        if (hasBold) sb.Append("**");
        if (hasStrike) sb.Append("~~");
        if (hasUnderline) sb.Append("</u>");
        if (hasHighlight) sb.Append("</mark>");
        if (hasTextColor) sb.Append("</span>");
        if (hasLink) sb.Append("](").Append(run.LinkUrl).Append(')');

        sb.Append(trailingWs);
    }

    private static string EscapeMarkdownInline(string text)
    {
        var sb = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c is '\\' or '*' or '`' or '<' or '>' or '~')
            {
                sb.Append('\\').Append(c);
            }
            else if (c == '=' && i + 1 < text.Length && text[i + 1] == '=')
            {
                sb.Append("\\==");
                i++;
            }
            else if (c == '[')
            {
                sb.Append("\\[");
            }
            else
            {
                sb.Append(c);
            }
        }
        return sb.ToString();
    }

    private static int ComputeSafeFenceLength(string code)
    {
        int maxRun = 0;
        int current = 0;
        foreach (char c in code)
        {
            if (c == '`')
            {
                current++;
                if (current > maxRun) maxRun = current;
            }
            else
            {
                current = 0;
            }
        }
        return Math.Max(3, maxRun + 1);
    }

    private static int ComputeSafeInlineCodeTicks(string code)
    {
        int maxRun = 0;
        int current = 0;
        foreach (char c in code)
        {
            if (c == '`')
            {
                current++;
                if (current > maxRun) maxRun = current;
            }
            else
            {
                current = 0;
            }
        }
        return maxRun + 1;
    }

    private static string[] SplitNormalizedLines(string text)
    {
        string trimmed = text.Replace("\r\n", "\n").TrimEnd('\n');
        return string.IsNullOrEmpty(trimmed) ? [""] : trimmed.Split('\n');
    }
}
