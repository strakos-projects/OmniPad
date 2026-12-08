using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using OmniPad.Core.Model;

namespace OmniPad.Core.Serialization;

public static partial class OpadParser
{
    public static OpadDocument Parse(string input)
    {
        if (string.IsNullOrEmpty(input))
            return OpadDocument.CreateEmpty();

        // Strip UTF-8 BOM if present and normalize newlines
        if (input[0] == '\uFEFF')
            input = input[1..];

        string normalized = input.Replace("\r\n", "\n").Replace('\r', '\n');
        string[] lines = normalized.Split('\n');

        var (metadata, startLine) = FrontmatterParser.Parse(lines);
        var blocks = ParseBlocks(lines, startLine, lines.Length);

        if (blocks.Count == 0)
            blocks.Add(new ParagraphBlock([]));

        return new OpadDocument
        {
            Metadata = metadata,
            Blocks = blocks
        };
    }

    public static List<OpadBlock> ParseBlocks(string[] lines, int start, int end)
    {
        var blocks = new List<OpadBlock>();
        int i = start;

        while (i < end)
        {
            string line = lines[i];

            if (string.IsNullOrWhiteSpace(line))
            {
                i++;
                continue;
            }

            // 1. Fenced code block (``` or ~~~)
            if (TryMatchCodeFence(line, out char fenceChar, out int fenceLen, out string language))
            {
                i++;
                var codeLines = new List<string>();
                while (i < end && !IsClosingFence(lines[i], fenceChar, fenceLen))
                {
                    codeLines.Add(lines[i]);
                    i++;
                }
                if (i < end) i++; // skip closing fence
                blocks.Add(new CodeBlock(string.Join("\n", codeLines), language));
                continue;
            }

            // 2. ATX Heading (# .. ######)
            if (TryMatchHeading(line, out int level, out string headingContent))
            {
                blocks.Add(new HeadingBlock(Math.Clamp(level, 1, 4), ParseInlines(headingContent)));
                i++;
                continue;
            }

            // 3. Horizontal rule / Divider (---, ***, ___)
            if (IsDivider(line))
            {
                blocks.Add(DividerBlock.Instance);
                i++;
                continue;
            }

            // 4. Callout or Blockquote (> ...)
            if (IsQuoteLine(line))
            {
                var quoteLines = new List<string>();
                while (i < end && IsQuoteLine(lines[i]))
                {
                    quoteLines.Add(StripQuotePrefix(lines[i]));
                    i++;
                }

                if (quoteLines.Count > 0 && TryMatchCalloutHeader(quoteLines[0], out CalloutKind kind, out string? customTitle))
                {
                    var bodyLines = quoteLines.Skip(1).ToArray();
                    var innerBlocks = bodyLines.Length > 0
                        ? ParseBlocks(bodyLines, 0, bodyLines.Length)
                        : [new ParagraphBlock([])];
                    if (innerBlocks.Count == 0)
                        innerBlocks.Add(new ParagraphBlock([]));
                    blocks.Add(new CalloutBlock(kind, customTitle, innerBlocks));
                }
                else
                {
                    var innerBlocks = ParseBlocks(quoteLines.ToArray(), 0, quoteLines.Count);
                    if (innerBlocks.Count == 0)
                        innerBlocks.Add(new ParagraphBlock([]));
                    blocks.Add(new QuoteBlock(innerBlocks));
                }
                continue;
            }

            // 5. GFM Table (header row + separator row)
            if (i + 1 < end && LooksLikeTableRow(line) && TryParseTableSeparator(lines[i + 1], out var alignments))
            {
                var rows = new List<List<List<OpadInline>>>();
                rows.Add(ParseTableRowCells(line));
                i += 2; // skip header + separator

                while (i < end && !string.IsNullOrWhiteSpace(lines[i]) && LooksLikeTableRow(lines[i]))
                {
                    rows.Add(ParseTableRowCells(lines[i]));
                    i++;
                }

                int colCount = Math.Max(alignments.Count, rows.Max(r => r.Count));
                while (alignments.Count < colCount)
                    alignments.Add(TableAlignment.None);
                foreach (var row in rows)
                {
                    while (row.Count < colCount)
                        row.Add([]);
                }

                blocks.Add(new TableBlock(rows, alignments, HasHeader: true));
                continue;
            }

            // 6. Task list (- [ ] / - [x])
            if (TryMatchTaskItem(line, out int taskIndent, out bool _, out string _))
            {
                var items = new List<TaskItem>();
                while (i < end && TryMatchTaskItem(lines[i], out _, out bool isChecked, out string content))
                {
                    items.Add(new TaskItem(isChecked, ParseInlines(content)));
                    i++;
                }
                blocks.Add(new TaskListBlock(items));
                continue;
            }

            // 7. Bullet list (- / * / +)
            if (TryMatchBulletItem(line, out int baseBulletIndent, out _))
            {
                blocks.Add(ParseBulletList(lines, ref i, end, baseBulletIndent));
                continue;
            }

            // 8. Ordered list (1. / 1))
            if (TryMatchOrderedItem(line, out int baseOrdIndent, out int startNum, out _))
            {
                blocks.Add(ParseOrderedList(lines, ref i, end, baseOrdIndent, startNum));
                continue;
            }

            // 9. Paragraph (merge consecutive non-special lines)
            var paraLines = new List<string>();
            while (i < end && !string.IsNullOrWhiteSpace(lines[i]))
            {
                if (paraLines.Count > 0 && IsBlockStarter(lines, i, end))
                    break;
                paraLines.Add(lines[i]);
                i++;
            }

            blocks.Add(ParseParagraph(paraLines));
        }

        return blocks;
    }

    private static ParagraphBlock ParseParagraph(List<string> paraLines)
    {
        var inlines = new List<OpadInline>();
        for (int idx = 0; idx < paraLines.Count; idx++)
        {
            string l = paraLines[idx];
            bool hardBreak = l.EndsWith("  ", StringComparison.Ordinal) || l.EndsWith("\\", StringComparison.Ordinal);
            if (l.EndsWith("\\", StringComparison.Ordinal))
                l = l[..^1];
            else
                l = l.TrimEnd();

            if (idx > 0)
            {
                bool prevHard = paraLines[idx - 1].EndsWith("  ", StringComparison.Ordinal) ||
                                paraLines[idx - 1].EndsWith("\\", StringComparison.Ordinal);
                if (prevHard)
                    inlines.Add(LineBreakInline.Instance);
                else
                    inlines.Add(new TextRun(" "));
            }

            inlines.AddRange(ParseInlines(l.TrimStart()));
        }

        return new ParagraphBlock(InlineNormalizer.Coalesce(inlines));
    }

    private static bool IsBlockStarter(string[] lines, int i, int end)
    {
        string l = lines[i];
        return TryMatchCodeFence(l, out _, out _, out _) ||
               TryMatchHeading(l, out _, out _) ||
               IsDivider(l) ||
               IsQuoteLine(l) ||
               TryMatchTaskItem(l, out _, out _, out _) ||
               TryMatchBulletItem(l, out _, out _) ||
               TryMatchOrderedItem(l, out _, out _, out _) ||
               (i + 1 < end && LooksLikeTableRow(l) && TryParseTableSeparator(lines[i + 1], out _));
    }

    private static BulletListBlock ParseBulletList(string[] lines, ref int i, int end, int baseIndent)
    {
        var items = new List<ListItem>();
        while (i < end)
        {
            if (string.IsNullOrWhiteSpace(lines[i]))
                break;

            if (TryMatchTaskItem(lines[i], out _, out _, out _))
                break;

            if (TryMatchBulletItem(lines[i], out int indent, out string content))
            {
                if (indent < baseIndent)
                    break;

                if (indent > baseIndent && items.Count > 0)
                {
                    var nested = ParseBulletList(lines, ref i, end, indent);
                    var prev = items[^1];
                    var children = prev.Children ?? [];
                    children.Add(nested);
                    items[^1] = prev with { Children = children };
                    continue;
                }

                items.Add(new ListItem(ParseInlines(content)));
                i++;
                continue;
            }

            if (TryMatchOrderedItem(lines[i], out int ordIndent, out int ordStart, out _) && ordIndent > baseIndent && items.Count > 0)
            {
                var nested = ParseOrderedList(lines, ref i, end, ordIndent, ordStart);
                var prev = items[^1];
                var children = prev.Children ?? [];
                children.Add(nested);
                items[^1] = prev with { Children = children };
                continue;
            }

            break;
        }
        return new BulletListBlock(items);
    }

    private static OrderedListBlock ParseOrderedList(string[] lines, ref int i, int end, int baseIndent, int startNumber)
    {
        var items = new List<ListItem>();
        while (i < end)
        {
            if (string.IsNullOrWhiteSpace(lines[i]))
                break;

            if (TryMatchOrderedItem(lines[i], out int indent, out _, out string content))
            {
                if (indent < baseIndent)
                    break;

                if (indent > baseIndent && items.Count > 0)
                {
                    var nested = ParseOrderedList(lines, ref i, end, indent, 1);
                    var prev = items[^1];
                    var children = prev.Children ?? [];
                    children.Add(nested);
                    items[^1] = prev with { Children = children };
                    continue;
                }

                items.Add(new ListItem(ParseInlines(content)));
                i++;
                continue;
            }

            if (!TryMatchTaskItem(lines[i], out _, out _, out _) &&
                TryMatchBulletItem(lines[i], out int bIndent, out _) && bIndent > baseIndent && items.Count > 0)
            {
                var nested = ParseBulletList(lines, ref i, end, bIndent);
                var prev = items[^1];
                var children = prev.Children ?? [];
                children.Add(nested);
                items[^1] = prev with { Children = children };
                continue;
            }

            break;
        }
        return new OrderedListBlock(items, startNumber);
    }

    // ==================== Block matchers ====================

    private static int CountIndent(string line)
    {
        int count = 0;
        foreach (char c in line)
        {
            if (c == ' ') count++;
            else if (c == '\t') count += 2;
            else break;
        }
        return count;
    }

    private static bool TryMatchCodeFence(string line, out char fenceChar, out int fenceLen, out string language)
    {
        fenceChar = '`';
        fenceLen = 0;
        language = "";
        var trimmed = line.TrimStart();
        if (trimmed.Length < 3 || (trimmed[0] != '`' && trimmed[0] != '~'))
            return false;

        char ch = trimmed[0];
        int len = 0;
        while (len < trimmed.Length && trimmed[len] == ch)
            len++;

        if (len < 3)
            return false;

        string rest = trimmed[len..].Trim();
        // Backtick fence info string cannot contain backticks
        if (ch == '`' && rest.Contains('`'))
            return false;

        fenceChar = ch;
        fenceLen = len;
        language = rest;
        return true;
    }

    private static bool IsClosingFence(string line, char fenceChar, int minLen)
    {
        var trimmed = line.Trim();
        if (trimmed.Length < minLen) return false;
        foreach (char c in trimmed)
        {
            if (c != fenceChar) return false;
        }
        return true;
    }

    private static bool TryMatchHeading(string line, out int level, out string content)
    {
        level = 0;
        content = "";
        var trimmed = line.TrimStart();
        if (trimmed.Length < 2 || trimmed[0] != '#')
            return false;

        int hashes = 0;
        while (hashes < trimmed.Length && hashes < 6 && trimmed[hashes] == '#')
            hashes++;

        if (hashes == 0 || hashes >= trimmed.Length || trimmed[hashes] != ' ')
            return false;

        level = hashes;
        content = trimmed[(hashes + 1)..].Trim();
        // Strip optional trailing ATX hashes like "## Title ##"
        content = TrailingHashesRegex().Replace(content, "").TrimEnd();
        return true;
    }

    private static bool IsDivider(string line)
    {
        var trimmed = line.Trim();
        if (trimmed.Length < 3) return false;
        char first = trimmed[0];
        if (first is not ('-' or '*' or '_')) return false;
        int count = 0;
        foreach (char c in trimmed)
        {
            if (c == first) count++;
            else if (c != ' ') return false;
        }
        return count >= 3;
    }

    private static bool IsQuoteLine(string line) => line.TrimStart().StartsWith('>');

    private static string StripQuotePrefix(string line)
    {
        var trimmed = line.TrimStart();
        if (!trimmed.StartsWith('>')) return line;
        trimmed = trimmed[1..];
        if (trimmed.StartsWith(' ')) trimmed = trimmed[1..];
        return trimmed;
    }

    private static bool TryMatchCalloutHeader(string firstLine, out CalloutKind kind, out string? customTitle)
    {
        kind = CalloutKind.Note;
        customTitle = null;

        var m = CalloutHeaderRegex().Match(firstLine.Trim());
        if (!m.Success)
            return false;

        if (!CalloutKindHelper.TryParseAlertTag(m.Groups[1].Value, out kind))
            return false;

        var title = m.Groups[2].Value.Trim();
        customTitle = string.IsNullOrEmpty(title) ? null : title;
        return true;
    }

    private static bool TryMatchTaskItem(string line, out int indent, out bool isChecked, out string content)
    {
        indent = CountIndent(line);
        isChecked = false;
        content = "";
        var trimmed = line.TrimStart();
        if (trimmed.Length < 6) return false;
        if (trimmed[0] is not ('-' or '*' or '+') || trimmed[1] != ' ') return false;
        if (trimmed[2] != '[' || trimmed[4] != ']' || trimmed[5] != ' ') return false;
        char mark = trimmed[3];
        if (mark is not (' ' or 'x' or 'X')) return false;

        isChecked = mark is 'x' or 'X';
        content = trimmed[6..];
        return true;
    }

    private static bool TryMatchBulletItem(string line, out int indent, out string content)
    {
        indent = CountIndent(line);
        content = "";
        var trimmed = line.TrimStart();
        if (trimmed.Length < 2) return false;
        if (trimmed[0] is not ('-' or '*' or '+') || trimmed[1] != ' ') return false;
        content = trimmed[2..];
        return true;
    }

    private static bool TryMatchOrderedItem(string line, out int indent, out int number, out string content)
    {
        indent = CountIndent(line);
        number = 1;
        content = "";
        var trimmed = line.TrimStart();
        int idx = 0;
        while (idx < trimmed.Length && char.IsDigit(trimmed[idx]))
            idx++;

        if (idx == 0 || idx + 1 >= trimmed.Length)
            return false;

        if ((trimmed[idx] != '.' && trimmed[idx] != ')') || trimmed[idx + 1] != ' ')
            return false;

        if (!int.TryParse(trimmed.AsSpan(0, idx), out number))
            number = 1;

        content = trimmed[(idx + 2)..];
        return true;
    }

    private static bool LooksLikeTableRow(string line)
    {
        var trimmed = line.Trim();
        return trimmed.Contains('|') && trimmed.Length >= 3;
    }

    private static bool TryParseTableSeparator(string line, out List<TableAlignment> alignments)
    {
        alignments = [];
        var trimmed = line.Trim();
        if (!trimmed.Contains('|') || !trimmed.Contains('-'))
            return false;

        if (trimmed.StartsWith('|')) trimmed = trimmed[1..];
        if (trimmed.EndsWith('|')) trimmed = trimmed[..^1];

        var parts = trimmed.Split('|');
        if (parts.Length == 0)
            return false;

        foreach (var raw in parts)
        {
            var cell = raw.Trim();
            if (cell.Length < 2) return false;
            bool leftColon = cell.StartsWith(':');
            bool rightColon = cell.EndsWith(':');
            string core = cell.Trim(':');
            if (core.Length < 1 || !core.All(c => c == '-'))
                return false;

            alignments.Add((leftColon, rightColon) switch
            {
                (true, true) => TableAlignment.Center,
                (true, false) => TableAlignment.Left,
                (false, true) => TableAlignment.Right,
                _ => TableAlignment.None
            });
        }

        return alignments.Count > 0;
    }

    private static List<List<OpadInline>> ParseTableRowCells(string line)
    {
        var trimmed = line.Trim();
        if (trimmed.StartsWith('|')) trimmed = trimmed[1..];
        if (trimmed.EndsWith('|') && !trimmed.EndsWith("\\|", StringComparison.Ordinal))
            trimmed = trimmed[..^1];

        var cells = new List<List<OpadInline>>();
        var current = new StringBuilder();
        bool inCode = false;

        for (int i = 0; i < trimmed.Length; i++)
        {
            char c = trimmed[i];
            if (c == '\\' && i + 1 < trimmed.Length && trimmed[i + 1] == '|')
            {
                current.Append('|');
                i++;
                continue;
            }
            if (c == '`')
            {
                inCode = !inCode;
                current.Append(c);
                continue;
            }
            if (c == '|' && !inCode)
            {
                cells.Add(ParseInlines(current.ToString().Trim()));
                current.Clear();
                continue;
            }
            current.Append(c);
        }
        cells.Add(ParseInlines(current.ToString().Trim()));
        return cells;
    }

    // ==================== Inline parser ====================

    private readonly record struct InlineState(
        InlineMarks Marks = InlineMarks.None,
        SemanticColor? TextColor = null,
        SemanticColor? HighlightColor = null,
        string? LinkUrl = null);

    public static List<OpadInline> ParseInlines(string text)
    {
        if (string.IsNullOrEmpty(text))
            return [];

        var output = new List<OpadInline>();
        ParseInlinesRecursive(text, 0, text.Length, default, output);
        return InlineNormalizer.Coalesce(output);
    }

    private static void ParseInlinesRecursive(
        string s,
        int start,
        int end,
        InlineState state,
        List<OpadInline> output)
    {
        var buffer = new StringBuilder();

        void Flush()
        {
            if (buffer.Length > 0)
            {
                output.Add(new TextRun(buffer.ToString(), state.Marks, state.TextColor, state.HighlightColor, state.LinkUrl));
                buffer.Clear();
            }
        }

        int i = start;
        while (i < end)
        {
            char c = s[i];

            // 1. Backslash escape
            if (c == '\\' && i + 1 < end && IsEscapable(s[i + 1]))
            {
                buffer.Append(s[i + 1]);
                i += 2;
                continue;
            }

            // 2. Inline code (`...` or ``...``)
            if (c == '`')
            {
                int ticks = 0;
                while (i + ticks < end && s[i + ticks] == '`') ticks++;
                int closeIdx = FindClosingBackticks(s, i + ticks, end, ticks);
                if (closeIdx >= 0)
                {
                    Flush();
                    string codeText = s[(i + ticks)..closeIdx];
                    if (codeText.Length >= 2 && codeText[0] == ' ' && codeText[^1] == ' ' && codeText.Trim().Length > 0)
                        codeText = codeText[1..^1];
                    output.Add(new TextRun(
                        codeText,
                        state.Marks | InlineMarks.Code,
                        state.TextColor,
                        state.HighlightColor,
                        state.LinkUrl));
                    i = closeIdx + ticks;
                    continue;
                }
            }

            // 3. Micro-HTML tags (<br>, <u>, <mark>, <span>, <strong>, <b>, <em>, <i>, <s>, <del>, <code>, <a>)
            if (c == '<')
            {
                if (TryParseHtmlTag(s, i, end, state, output, Flush, out int nextIndex))
                {
                    i = nextIndex;
                    continue;
                }
            }

            // 4. Markdown link [label](url)
            if (c == '[' && state.LinkUrl is null)
            {
                if (TryParseMarkdownLink(s, i, end, state, output, Flush, out int nextIndex))
                {
                    i = nextIndex;
                    continue;
                }
            }

            // 5. Bare autolink https://... or http://...
            if (c == 'h' && state.LinkUrl is null &&
                (StartsWithAt(s, i, end, "https://") || StartsWithAt(s, i, end, "http://")) &&
                (i == start || !char.IsLetterOrDigit(s[i - 1])))
            {
                int urlEnd = i;
                while (urlEnd < end && !char.IsWhiteSpace(s[urlEnd]) && s[urlEnd] is not ('<' or '>' or '"' or '\''))
                    urlEnd++;
                while (urlEnd > i && s[urlEnd - 1] is '.' or ',' or ';' or ':' or '!' or '?' or ')' or ']')
                    urlEnd--;

                if (urlEnd > i + 8)
                {
                    Flush();
                    string url = s[i..urlEnd];
                    output.Add(new TextRun(url, state.Marks, state.TextColor, state.HighlightColor, url));
                    i = urlEnd;
                    continue;
                }
            }

            // 6. ***Bold+Italic***
            if (c == '*' && i + 2 < end && s[i + 1] == '*' && s[i + 2] == '*')
            {
                int close = FindClosingDelimiter(s, i + 3, end, "***");
                if (close > i + 3)
                {
                    Flush();
                    ParseInlinesRecursive(s, i + 3, close, state with { Marks = state.Marks | InlineMarks.Bold | InlineMarks.Italic }, output);
                    i = close + 3;
                    continue;
                }
            }

            // 7. **Bold** or __Bold__
            if ((c == '*' && i + 1 < end && s[i + 1] == '*') ||
                (c == '_' && i + 1 < end && s[i + 1] == '_' && IsBoundaryBefore(s, start, i)))
            {
                string delim = c == '*' ? "**" : "__";
                int close = FindClosingDelimiter(s, i + 2, end, delim, requireBoundaryAfter: c == '_');
                if (close > i + 2)
                {
                    Flush();
                    ParseInlinesRecursive(s, i + 2, close, state with { Marks = state.Marks | InlineMarks.Bold }, output);
                    i = close + 2;
                    continue;
                }
            }

            // 8. ~~Strikethrough~~
            if (c == '~' && i + 1 < end && s[i + 1] == '~')
            {
                int close = FindClosingDelimiter(s, i + 2, end, "~~");
                if (close > i + 2)
                {
                    Flush();
                    ParseInlinesRecursive(s, i + 2, close, state with { Marks = state.Marks | InlineMarks.Strikethrough }, output);
                    i = close + 2;
                    continue;
                }
            }

            // 9. ==Highlight== (Obsidian / UX shorthand -> Yellow)
            if (c == '=' && i + 1 < end && s[i + 1] == '=')
            {
                int close = FindClosingDelimiter(s, i + 2, end, "==");
                if (close > i + 2)
                {
                    Flush();
                    ParseInlinesRecursive(s, i + 2, close, state with { HighlightColor = SemanticColor.Yellow }, output);
                    i = close + 2;
                    continue;
                }
            }

            // 10. *Italic* or _Italic_
            if ((c == '*' && i + 1 < end && s[i + 1] != ' ' && s[i + 1] != '*') ||
                (c == '_' && i + 1 < end && s[i + 1] != ' ' && s[i + 1] != '_' && IsBoundaryBefore(s, start, i)))
            {
                int close = FindClosingSingleChar(s, i + 1, end, c, requireBoundaryAfter: c == '_');
                if (close > i + 1)
                {
                    Flush();
                    ParseInlinesRecursive(s, i + 1, close, state with { Marks = state.Marks | InlineMarks.Italic }, output);
                    i = close + 1;
                    continue;
                }
            }

            buffer.Append(c);
            i++;
        }

        Flush();
    }

    private static bool TryParseHtmlTag(
        string s,
        int index,
        int end,
        InlineState state,
        List<OpadInline> output,
        Action flush,
        out int nextIndex)
    {
        nextIndex = index;
        int gt = s.IndexOf('>', index + 1);
        if (gt < 0 || gt >= end)
            return false;

        string tagContent = s[(index + 1)..gt].Trim();
        if (string.IsNullOrEmpty(tagContent))
            return false;

        // Autolink <https://...>
        if ((tagContent.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
             tagContent.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) &&
            !tagContent.Contains(' '))
        {
            flush();
            output.Add(new TextRun(tagContent, state.Marks, state.TextColor, state.HighlightColor, tagContent));
            nextIndex = gt + 1;
            return true;
        }

        // Self-closing <br> / <br/>
        if (tagContent.Equals("br", StringComparison.OrdinalIgnoreCase) ||
            tagContent.Equals("br/", StringComparison.OrdinalIgnoreCase) ||
            tagContent.Equals("br /", StringComparison.OrdinalIgnoreCase))
        {
            flush();
            output.Add(LineBreakInline.Instance);
            nextIndex = gt + 1;
            return true;
        }

        // Ignore stray closing tags for supported inline tags
        if (tagContent.StartsWith('/'))
            return false;

        // Extract tag name & attributes
        int spaceIdx = tagContent.IndexOfAny([' ', '\t']);
        string tagName = (spaceIdx < 0 ? tagContent : tagContent[..spaceIdx]).TrimEnd('/').ToLowerInvariant();
        string attrs = spaceIdx < 0 ? "" : tagContent[(spaceIdx + 1)..];

        if (tagName is not ("u" or "mark" or "span" or "strong" or "b" or "em" or "i" or "s" or "del" or "code" or "a"))
            return false;

        int closeTagStart = FindMatchingCloseTag(s, gt + 1, end, tagName, out int closeTagEnd);
        if (closeTagStart < 0)
        {
            // Tolerant fallback for AI-generated unclosed tags: treat tag syntax as literal text rather than crashing
            return false;
        }

        InlineState childState = state;
        switch (tagName)
        {
            case "u":
                childState = childState with { Marks = childState.Marks | InlineMarks.Underline };
                break;
            case "strong" or "b":
                childState = childState with { Marks = childState.Marks | InlineMarks.Bold };
                break;
            case "em" or "i":
                childState = childState with { Marks = childState.Marks | InlineMarks.Italic };
                break;
            case "s" or "del":
                childState = childState with { Marks = childState.Marks | InlineMarks.Strikethrough };
                break;
            case "code":
                flush();
                string rawCode = WebUtility.HtmlDecode(s[(gt + 1)..closeTagStart]);
                output.Add(new TextRun(rawCode, state.Marks | InlineMarks.Code, state.TextColor, state.HighlightColor, state.LinkUrl));
                nextIndex = closeTagEnd;
                return true;
            case "mark":
                var markColor = ExtractColorFromAttributes(attrs, preferBackground: true) ?? SemanticColor.Yellow;
                childState = childState with { HighlightColor = markColor };
                break;
            case "span":
                var fg = ExtractColorFromAttributes(attrs, preferBackground: false);
                var bg = ExtractBackgroundFromStyle(attrs);
                if (fg.HasValue) childState = childState with { TextColor = fg };
                if (bg.HasValue) childState = childState with { HighlightColor = bg };
                break;
            case "a":
                var href = ExtractAttribute(attrs, "href");
                if (!string.IsNullOrWhiteSpace(href))
                    childState = childState with { LinkUrl = WebUtility.HtmlDecode(href) };
                break;
        }

        flush();
        ParseInlinesRecursive(s, gt + 1, closeTagStart, childState, output);
        nextIndex = closeTagEnd;
        return true;
    }

    private static int FindMatchingCloseTag(string s, int searchStart, int end, string tagName, out int closeTagEnd)
    {
        closeTagEnd = -1;
        int depth = 1;
        int i = searchStart;

        while (i < end)
        {
            int lt = s.IndexOf('<', i);
            if (lt < 0 || lt >= end)
                return -1;

            int gt = s.IndexOf('>', lt + 1);
            if (gt < 0 || gt >= end)
                return -1;

            string inner = s[(lt + 1)..gt].Trim();
            if (inner.StartsWith('/'))
            {
                string closeName = inner[1..].Trim().ToLowerInvariant();
                if (closeName == tagName)
                {
                    depth--;
                    if (depth == 0)
                    {
                        closeTagEnd = gt + 1;
                        return lt;
                    }
                }
            }
            else if (!inner.EndsWith('/'))
            {
                int sp = inner.IndexOfAny([' ', '\t']);
                string openName = (sp < 0 ? inner : inner[..sp]).ToLowerInvariant();
                if (openName == tagName)
                    depth++;
            }

            i = gt + 1;
        }

        return -1;
    }

    private static bool TryParseMarkdownLink(
        string s,
        int start,
        int end,
        InlineState state,
        List<OpadInline> output,
        Action flush,
        out int nextIndex)
    {
        nextIndex = start;
        int depth = 0;
        int closeBracket = -1;
        for (int i = start; i < end; i++)
        {
            if (s[i] == '\\' && i + 1 < end) { i++; continue; }
            if (s[i] == '[') depth++;
            else if (s[i] == ']')
            {
                depth--;
                if (depth == 0) { closeBracket = i; break; }
            }
        }

        if (closeBracket < 0 || closeBracket + 1 >= end || s[closeBracket + 1] != '(')
            return false;

        int parenDepth = 0;
        int closeParen = -1;
        for (int i = closeBracket + 1; i < end; i++)
        {
            if (s[i] == '(') parenDepth++;
            else if (s[i] == ')')
            {
                parenDepth--;
                if (parenDepth == 0) { closeParen = i; break; }
            }
        }

        if (closeParen < 0)
            return false;

        string url = s[(closeBracket + 2)..closeParen].Trim();
        if (url.StartsWith('<') && url.EndsWith('>') && url.Length > 2)
            url = url[1..^1];

        if (string.IsNullOrEmpty(url))
            return false;

        flush();
        ParseInlinesRecursive(s, start + 1, closeBracket, state with { LinkUrl = url }, output);
        nextIndex = closeParen + 1;
        return true;
    }

    private static SemanticColor? ExtractColorFromAttributes(string attrs, bool preferBackground)
    {
        var dataColor = ExtractAttribute(attrs, "data-color");
        if (!string.IsNullOrWhiteSpace(dataColor))
            return SemanticColorHelper.Parse(dataColor);

        var style = ExtractAttribute(attrs, "style");
        if (string.IsNullOrWhiteSpace(style))
            return null;

        if (preferBackground)
        {
            var bg = ExtractCssProperty(style, "background-color") ?? ExtractCssProperty(style, "background");
            if (bg is not null) return SemanticColorHelper.Parse(bg);
        }

        var fg = ExtractCssProperty(style, "color");
        return SemanticColorHelper.Parse(fg);
    }

    private static SemanticColor? ExtractBackgroundFromStyle(string attrs)
    {
        var style = ExtractAttribute(attrs, "style");
        if (string.IsNullOrWhiteSpace(style))
            return null;

        var bg = ExtractCssProperty(style, "background-color") ?? ExtractCssProperty(style, "background");
        return SemanticColorHelper.Parse(bg);
    }

    public static string? ExtractAttribute(string attrs, string attrName)
    {
        if (string.IsNullOrWhiteSpace(attrs)) return null;
        var m = Regex.Match(
            attrs,
            $@"\b{Regex.Escape(attrName)}\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s""'=<>`]+))",
            RegexOptions.IgnoreCase);
        if (!m.Success) return null;
        return m.Groups[1].Success ? m.Groups[1].Value
             : m.Groups[2].Success ? m.Groups[2].Value
             : m.Groups[3].Value;
    }

    public static string? ExtractCssProperty(string style, string property)
    {
        foreach (var decl in style.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            int colon = decl.IndexOf(':');
            if (colon <= 0) continue;
            string name = decl[..colon].Trim();
            if (name.Equals(property, StringComparison.OrdinalIgnoreCase))
            {
                string val = decl[(colon + 1)..].Trim();
                int imp = val.IndexOf("!important", StringComparison.OrdinalIgnoreCase);
                if (imp >= 0) val = val[..imp].Trim();
                return val;
            }
        }
        return null;
    }

    private static bool IsEscapable(char c) =>
        c is '\\' or '*' or '_' or '`' or '~' or '[' or ']' or '(' or ')' or '<' or '>' or '#' or '-' or '|' or '=';

    private static int FindClosingBackticks(string s, int start, int end, int count)
    {
        int i = start;
        while (i < end)
        {
            if (s[i] == '`')
            {
                int run = 0;
                while (i + run < end && s[i + run] == '`') run++;
                if (run == count)
                    return i;
                i += run;
                continue;
            }
            i++;
        }
        return -1;
    }

    private static int FindClosingDelimiter(string s, int start, int end, string delim, bool requireBoundaryAfter = false)
    {
        int i = start;
        while (i <= end - delim.Length)
        {
            if (s[i] == '\\') { i += 2; continue; }
            if (s[i] == '`')
            {
                int nextTick = s.IndexOf('`', i + 1);
                if (nextTick > 0 && nextTick < end) { i = nextTick + 1; continue; }
            }
            if (StartsWithAt(s, i, end, delim))
            {
                if (!requireBoundaryAfter || IsBoundaryAfter(s, end, i + delim.Length))
                    return i;
            }
            i++;
        }
        return -1;
    }

    private static int FindClosingSingleChar(string s, int start, int end, char delim, bool requireBoundaryAfter)
    {
        int i = start;
        while (i < end)
        {
            if (s[i] == '\\') { i += 2; continue; }
            if (s[i] == '`')
            {
                int nextTick = s.IndexOf('`', i + 1);
                if (nextTick > 0 && nextTick < end) { i = nextTick + 1; continue; }
            }
            if (s[i] == delim && s[i - 1] != ' ')
            {
                // Skip double-delim inside single-delim (e.g., *a **b** c*)
                if (i + 1 < end && s[i + 1] == delim)
                {
                    i += 2;
                    continue;
                }
                if (!requireBoundaryAfter || IsBoundaryAfter(s, end, i + 1))
                    return i;
            }
            i++;
        }
        return -1;
    }

    private static bool IsBoundaryBefore(string s, int start, int index) =>
        index <= start || !char.IsLetterOrDigit(s[index - 1]);

    private static bool IsBoundaryAfter(string s, int end, int nextIndex) =>
        nextIndex >= end || !char.IsLetterOrDigit(s[nextIndex]);

    private static bool StartsWithAt(string s, int index, int end, string value)
    {
        if (index + value.Length > end) return false;
        return s.AsSpan(index, value.Length).Equals(value.AsSpan(), StringComparison.Ordinal);
    }

    [GeneratedRegex(@"\s+#+$")]
    private static partial Regex TrailingHashesRegex();

    [GeneratedRegex(@"^\[!([A-Za-z]+)\]\s*(.*)$")]
    private static partial Regex CalloutHeaderRegex();
}
