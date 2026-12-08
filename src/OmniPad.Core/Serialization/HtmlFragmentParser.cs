using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using OmniPad.Core.Model;

namespace OmniPad.Core.Serialization;

/// <summary>
/// Zero-dependency HTML fragment parser optimized for Smart Paste from ChatGPT, Claude, Gemini,
/// browsers, and Office/CF_HTML clipboard payloads.
/// </summary>
public static partial class HtmlFragmentParser
{
    private readonly record struct InlineContext(
        InlineMarks Marks = InlineMarks.None,
        SemanticColor? TextColor = null,
        SemanticColor? HighlightColor = null,
        string? LinkUrl = null);

    public static List<OpadBlock> ParseFragment(string html)
    {
        if (string.IsNullOrWhiteSpace(html))
            return [];

        html = ExtractCfHtmlFragment(html);
        html = StripIgnoredSubtrees(html);

        var tokens = Tokenize(html);
        var blocks = new List<OpadBlock>();
        int pos = 0;
        ParseBlockSequence(tokens, ref pos, stopTag: null, blocks);

        if (blocks.Count == 0)
        {
            string plain = WebUtility.HtmlDecode(Regex.Replace(html, "<[^>]+>", "")).Trim();
            if (!string.IsNullOrEmpty(plain))
                blocks.Add(new ParagraphBlock([new TextRun(plain)]));
        }

        return blocks;
    }

    public static string ExtractCfHtmlFragment(string raw)
    {
        const string startMarker = "<!--StartFragment-->";
        const string endMarker = "<!--EndFragment-->";

        int startIdx = raw.IndexOf(startMarker, StringComparison.OrdinalIgnoreCase);
        int endIdx = raw.IndexOf(endMarker, StringComparison.OrdinalIgnoreCase);

        if (startIdx >= 0 && endIdx > startIdx)
            return raw[(startIdx + startMarker.Length)..endIdx];

        // Strip CF_HTML metadata header if present
        int htmlStart = raw.IndexOf('<');
        return htmlStart >= 0 ? raw[htmlStart..] : raw;
    }

    private static string StripIgnoredSubtrees(string html)
    {
        html = IgnoredSubtreeRegex().Replace(html, "");
        html = HtmlCommentRegex().Replace(html, "");
        return html;
    }

    private sealed record HtmlToken(bool IsTag, bool IsClosing, bool IsSelfClosing, string NameOrText, string Attrs);

    private static List<HtmlToken> Tokenize(string html)
    {
        var tokens = new List<HtmlToken>();
        int i = 0;
        int len = html.Length;

        while (i < len)
        {
            int lt = html.IndexOf('<', i);
            if (lt < 0)
            {
                tokens.Add(new HtmlToken(false, false, false, html[i..], ""));
                break;
            }

            if (lt > i)
                tokens.Add(new HtmlToken(false, false, false, html[i..lt], ""));

            int gt = FindTagEnd(html, lt + 1);
            if (gt < 0)
            {
                tokens.Add(new HtmlToken(false, false, false, html[lt..], ""));
                break;
            }

            string rawTag = html[(lt + 1)..gt].Trim();
            if (string.IsNullOrEmpty(rawTag) || rawTag.StartsWith('!') || rawTag.StartsWith('?'))
            {
                i = gt + 1;
                continue;
            }

            bool isClosing = rawTag.StartsWith('/');
            bool isSelfClosing = rawTag.EndsWith('/');
            if (isClosing) rawTag = rawTag[1..].Trim();
            if (isSelfClosing) rawTag = rawTag[..^1].Trim();

            int sp = rawTag.IndexOfAny([' ', '\t', '\r', '\n']);
            string name = (sp < 0 ? rawTag : rawTag[..sp]).ToLowerInvariant();
            string attrs = sp < 0 ? "" : rawTag[(sp + 1)..];

            if (name is "br" or "hr" or "img" or "input" or "meta" or "link")
                isSelfClosing = true;

            tokens.Add(new HtmlToken(true, isClosing, isSelfClosing, name, attrs));
            i = gt + 1;
        }

        return tokens;
    }

    private static int FindTagEnd(string html, int start)
    {
        char quote = '\0';
        for (int i = start; i < html.Length; i++)
        {
            char c = html[i];
            if (quote != '\0')
            {
                if (c == quote) quote = '\0';
            }
            else
            {
                if (c is '"' or '\'') quote = c;
                else if (c == '>') return i;
            }
        }
        return -1;
    }

    private static void ParseBlockSequence(List<HtmlToken> tokens, ref int pos, string? stopTag, List<OpadBlock> blocks)
    {
        var pendingInlines = new List<OpadInline>();
        var styleStack = new Stack<(string Tag, InlineContext Context)>();
        var currentCtx = new InlineContext();

        void FlushParagraph()
        {
            var cleaned = TrimInlineWhitespace(InlineNormalizer.Coalesce(pendingInlines));
            pendingInlines.Clear();
            if (cleaned.Count > 0)
                blocks.Add(new ParagraphBlock(cleaned));
        }

        while (pos < tokens.Count)
        {
            var tok = tokens[pos];

            if (tok.IsTag && tok.IsClosing)
            {
                if (stopTag is not null && tok.NameOrText == stopTag)
                {
                    pos++;
                    break;
                }

                // Pop inline style if matching
                if (styleStack.Count > 0 && styleStack.Any(s => s.Tag == tok.NameOrText))
                {
                    while (styleStack.Count > 0)
                    {
                        var popped = styleStack.Pop();
                        currentCtx = popped.Context;
                        if (popped.Tag == tok.NameOrText)
                            break;
                    }
                }
                else if (tok.NameOrText is "p" or "div" or "section" or "article")
                {
                    FlushParagraph();
                }

                pos++;
                continue;
            }

            if (!tok.IsTag)
            {
                string decoded = CollapseWhitespace(WebUtility.HtmlDecode(tok.NameOrText));
                if (!string.IsNullOrEmpty(decoded))
                {
                    if (pendingInlines.Count == 0 && decoded == " ")
                    {
                        // skip leading space at start of paragraph
                    }
                    else
                    {
                        pendingInlines.Add(new TextRun(decoded, currentCtx.Marks, currentCtx.TextColor, currentCtx.HighlightColor, currentCtx.LinkUrl));
                    }
                }
                pos++;
                continue;
            }

            // Opening tag
            switch (tok.NameOrText)
            {
                case "h1" or "h2" or "h3" or "h4" or "h5" or "h6":
                    FlushParagraph();
                    int level = Math.Clamp(tok.NameOrText[1] - '0', 1, 4);
                    pos++;
                    var headingInlines = CollectInlinesUntilClose(tokens, ref pos, tok.NameOrText, currentCtx);
                    if (headingInlines.Count > 0)
                        blocks.Add(new HeadingBlock(level, headingInlines));
                    break;

                case "p":
                    FlushParagraph();
                    pos++;
                    var pInlines = CollectInlinesUntilClose(tokens, ref pos, "p", currentCtx);
                    if (pInlines.Count > 0)
                        blocks.Add(new ParagraphBlock(pInlines));
                    break;

                case "pre":
                    FlushParagraph();
                    pos++;
                    blocks.Add(ParsePreCodeBlock(tokens, ref pos));
                    break;

                case "ul" or "ol":
                    FlushParagraph();
                    bool ordered = tok.NameOrText == "ol";
                    pos++;
                    var listBlock = ParseListBlock(tokens, ref pos, ordered);
                    if (listBlock is not null)
                        blocks.Add(listBlock);
                    break;

                case "blockquote":
                    FlushParagraph();
                    pos++;
                    var quoteBlocks = new List<OpadBlock>();
                    ParseBlockSequence(tokens, ref pos, "blockquote", quoteBlocks);
                    if (quoteBlocks.Count > 0)
                        blocks.Add(new QuoteBlock(quoteBlocks));
                    break;

                case "table":
                    FlushParagraph();
                    pos++;
                    var table = ParseTableBlock(tokens, ref pos);
                    if (table is not null)
                        blocks.Add(table);
                    break;

                case "hr":
                    FlushParagraph();
                    blocks.Add(DividerBlock.Instance);
                    pos++;
                    break;

                case "br":
                    pendingInlines.Add(LineBreakInline.Instance);
                    pos++;
                    break;

                case "div" or "section" or "article" or "main" or "header" or "footer":
                    FlushParagraph();
                    pos++;
                    break;

                default:
                    if (!tok.IsSelfClosing && TryPushInlineTag(tok, currentCtx, out var nextCtx))
                    {
                        styleStack.Push((tok.NameOrText, currentCtx));
                        currentCtx = nextCtx;
                    }
                    pos++;
                    break;
            }
        }

        FlushParagraph();
    }

    private static List<OpadInline> CollectInlinesUntilClose(
        List<HtmlToken> tokens,
        ref int pos,
        string closeTag,
        InlineContext baseCtx)
    {
        var inlines = new List<OpadInline>();
        var stack = new Stack<(string Tag, InlineContext Ctx)>();
        var ctx = baseCtx;

        while (pos < tokens.Count)
        {
            var tok = tokens[pos];
            if (tok.IsTag && tok.IsClosing)
            {
                if (tok.NameOrText == closeTag)
                {
                    pos++;
                    break;
                }
                if (stack.Any(s => s.Tag == tok.NameOrText))
                {
                    while (stack.Count > 0)
                    {
                        var p = stack.Pop();
                        ctx = p.Ctx;
                        if (p.Tag == tok.NameOrText) break;
                    }
                }
                pos++;
                continue;
            }

            if (!tok.IsTag)
            {
                string decoded = CollapseWhitespace(WebUtility.HtmlDecode(tok.NameOrText));
                if (!string.IsNullOrEmpty(decoded))
                    inlines.Add(new TextRun(decoded, ctx.Marks, ctx.TextColor, ctx.HighlightColor, ctx.LinkUrl));
                pos++;
                continue;
            }

            if (tok.NameOrText == "br")
            {
                inlines.Add(LineBreakInline.Instance);
                pos++;
                continue;
            }

            if (!tok.IsSelfClosing && TryPushInlineTag(tok, ctx, out var nextCtx))
            {
                stack.Push((tok.NameOrText, ctx));
                ctx = nextCtx;
            }

            pos++;
        }

        return TrimInlineWhitespace(InlineNormalizer.Coalesce(inlines));
    }

    private static CodeBlock ParsePreCodeBlock(List<HtmlToken> tokens, ref int pos)
    {
        var sb = new StringBuilder();
        string lang = "";

        while (pos < tokens.Count)
        {
            var tok = tokens[pos];
            if (tok.IsTag && tok.IsClosing && tok.NameOrText == "pre")
            {
                pos++;
                break;
            }

            if (tok.IsTag && !tok.IsClosing && tok.NameOrText == "code" && string.IsNullOrEmpty(lang))
            {
                var cls = OpadParser.ExtractAttribute(tok.Attrs, "class");
                if (!string.IsNullOrWhiteSpace(cls))
                {
                    var m = Regex.Match(cls, @"(?:language-|lang-)([A-Za-z0-9_+#-]+)");
                    if (m.Success) lang = m.Groups[1].Value;
                }
            }
            else if (tok.IsTag && tok.NameOrText == "br")
            {
                sb.Append('\n');
            }
            else if (!tok.IsTag)
            {
                sb.Append(WebUtility.HtmlDecode(tok.NameOrText));
            }

            pos++;
        }

        string code = sb.ToString().Replace("\r\n", "\n").TrimEnd('\n');
        return new CodeBlock(code, lang);
    }

    private static OpadBlock? ParseListBlock(List<HtmlToken> tokens, ref int pos, bool ordered)
    {
        string closeTag = ordered ? "ol" : "ul";
        var regularItems = new List<ListItem>();
        var taskItems = new List<TaskItem>();
        bool hasAnyCheckbox = false;

        while (pos < tokens.Count)
        {
            var tok = tokens[pos];
            if (tok.IsTag && tok.IsClosing && tok.NameOrText == closeTag)
            {
                pos++;
                break;
            }

            if (tok.IsTag && !tok.IsClosing && tok.NameOrText == "li")
            {
                pos++;
                var (itemInlines, children, isTask, isChecked) = ParseListItem(tokens, ref pos);
                if (isTask)
                {
                    hasAnyCheckbox = true;
                    taskItems.Add(new TaskItem(isChecked, itemInlines));
                }
                else
                {
                    regularItems.Add(new ListItem(itemInlines, children.Count > 0 ? children : null));
                }
                continue;
            }

            pos++;
        }

        if (hasAnyCheckbox && regularItems.Count == 0 && taskItems.Count > 0)
            return new TaskListBlock(taskItems);

        if (hasAnyCheckbox && taskItems.Count > 0)
        {
            foreach (var r in regularItems)
                taskItems.Add(new TaskItem(false, r.Inlines));
            return new TaskListBlock(taskItems);
        }

        if (regularItems.Count == 0)
            return null;

        return ordered ? new OrderedListBlock(regularItems) : new BulletListBlock(regularItems);
    }

    private static (List<OpadInline> Inlines, List<OpadBlock> Children, bool IsTask, bool IsChecked) ParseListItem(
        List<HtmlToken> tokens,
        ref int pos)
    {
        var inlines = new List<OpadInline>();
        var children = new List<OpadBlock>();
        bool isTask = false;
        bool isChecked = false;
        var stack = new Stack<(string Tag, InlineContext Ctx)>();
        var ctx = new InlineContext();

        while (pos < tokens.Count)
        {
            var tok = tokens[pos];
            if (tok.IsTag && tok.IsClosing && tok.NameOrText == "li")
            {
                pos++;
                break;
            }

            if (tok.IsTag && !tok.IsClosing && tok.NameOrText is "ul" or "ol")
            {
                bool subOrdered = tok.NameOrText == "ol";
                pos++;
                var sub = ParseListBlock(tokens, ref pos, subOrdered);
                if (sub is not null) children.Add(sub);
                continue;
            }

            if (tok.IsTag && !tok.IsClosing && tok.NameOrText == "input")
            {
                var type = OpadParser.ExtractAttribute(tok.Attrs, "type");
                if (string.Equals(type, "checkbox", StringComparison.OrdinalIgnoreCase))
                {
                    isTask = true;
                    isChecked = tok.Attrs.Contains("checked", StringComparison.OrdinalIgnoreCase);
                }
                pos++;
                continue;
            }

            if (tok.IsTag && tok.IsClosing)
            {
                if (stack.Any(s => s.Tag == tok.NameOrText))
                {
                    while (stack.Count > 0)
                    {
                        var p = stack.Pop();
                        ctx = p.Ctx;
                        if (p.Tag == tok.NameOrText) break;
                    }
                }
                pos++;
                continue;
            }

            if (!tok.IsTag)
            {
                string decoded = CollapseWhitespace(WebUtility.HtmlDecode(tok.NameOrText));
                if (!string.IsNullOrEmpty(decoded))
                    inlines.Add(new TextRun(decoded, ctx.Marks, ctx.TextColor, ctx.HighlightColor, ctx.LinkUrl));
                pos++;
                continue;
            }

            if (tok.NameOrText == "br")
            {
                inlines.Add(LineBreakInline.Instance);
                pos++;
                continue;
            }

            if (!tok.IsSelfClosing && TryPushInlineTag(tok, ctx, out var nextCtx))
            {
                stack.Push((tok.NameOrText, ctx));
                ctx = nextCtx;
            }

            pos++;
        }

        return (TrimInlineWhitespace(InlineNormalizer.Coalesce(inlines)), children, isTask, isChecked);
    }

    private static TableBlock? ParseTableBlock(List<HtmlToken> tokens, ref int pos)
    {
        var rows = new List<List<List<OpadInline>>>();
        List<List<OpadInline>>? currentRow = null;

        while (pos < tokens.Count)
        {
            var tok = tokens[pos];
            if (tok.IsTag && tok.IsClosing && tok.NameOrText == "table")
            {
                pos++;
                break;
            }

            if (tok.IsTag && !tok.IsClosing && tok.NameOrText == "tr")
            {
                currentRow = [];
                pos++;
                continue;
            }

            if (tok.IsTag && tok.IsClosing && tok.NameOrText == "tr")
            {
                if (currentRow is { Count: > 0 })
                    rows.Add(currentRow);
                currentRow = null;
                pos++;
                continue;
            }

            if (tok.IsTag && !tok.IsClosing && tok.NameOrText is "th" or "td")
            {
                string cellTag = tok.NameOrText;
                pos++;
                var cellInlines = CollectInlinesUntilClose(tokens, ref pos, cellTag, new InlineContext());
                currentRow ??= [];
                currentRow.Add(cellInlines);
                continue;
            }

            pos++;
        }

        if (currentRow is { Count: > 0 })
            rows.Add(currentRow);

        if (rows.Count == 0)
            return null;

        int cols = rows.Max(r => r.Count);
        foreach (var r in rows)
            while (r.Count < cols) r.Add([]);

        var aligns = Enumerable.Repeat(TableAlignment.None, cols).ToList();
        return new TableBlock(rows, aligns, HasHeader: true);
    }

    private static bool TryPushInlineTag(HtmlToken tok, InlineContext current, out InlineContext next)
    {
        next = current;
        switch (tok.NameOrText)
        {
            case "strong" or "b":
                next = current with { Marks = current.Marks | InlineMarks.Bold };
                return true;
            case "em" or "i":
                next = current with { Marks = current.Marks | InlineMarks.Italic };
                return true;
            case "u":
                next = current with { Marks = current.Marks | InlineMarks.Underline };
                return true;
            case "s" or "del" or "strike":
                next = current with { Marks = current.Marks | InlineMarks.Strikethrough };
                return true;
            case "code" or "kbd":
                next = current with { Marks = current.Marks | InlineMarks.Code };
                return true;
            case "mark":
                var markColor = ExtractSemanticBg(tok.Attrs) ?? SemanticColor.Yellow;
                next = current with { HighlightColor = markColor };
                return true;
            case "a":
                var href = OpadParser.ExtractAttribute(tok.Attrs, "href");
                if (!string.IsNullOrWhiteSpace(href) && !href.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase))
                {
                    next = current with { LinkUrl = WebUtility.HtmlDecode(href) };
                    return true;
                }
                return false;
            case "span":
                var style = OpadParser.ExtractAttribute(tok.Attrs, "style") ?? "";
                var marks = current.Marks;
                var fw = OpadParser.ExtractCssProperty(style, "font-weight");
                if (fw is "bold" or "600" or "700" or "800" or "900")
                    marks |= InlineMarks.Bold;
                var fs = OpadParser.ExtractCssProperty(style, "font-style");
                if (fs is "italic")
                    marks |= InlineMarks.Italic;
                var td = OpadParser.ExtractCssProperty(style, "text-decoration") ?? "";
                if (td.Contains("underline", StringComparison.OrdinalIgnoreCase))
                    marks |= InlineMarks.Underline;
                if (td.Contains("line-through", StringComparison.OrdinalIgnoreCase))
                    marks |= InlineMarks.Strikethrough;

                var fg = ExtractSemanticFg(tok.Attrs);
                var bg = ExtractSemanticBg(tok.Attrs);
                next = current with
                {
                    Marks = marks,
                    TextColor = fg ?? current.TextColor,
                    HighlightColor = bg ?? current.HighlightColor
                };
                return marks != current.Marks || fg.HasValue || bg.HasValue;
            default:
                return false;
        }
    }

    private static SemanticColor? ExtractSemanticFg(string attrs)
    {
        var dc = OpadParser.ExtractAttribute(attrs, "data-color");
        if (!string.IsNullOrWhiteSpace(dc))
            return SemanticColorHelper.Parse(dc);

        var style = OpadParser.ExtractAttribute(attrs, "style");
        if (string.IsNullOrWhiteSpace(style)) return null;

        var color = OpadParser.ExtractCssProperty(style, "color");
        return SemanticColorHelper.Parse(color);
    }

    private static SemanticColor? ExtractSemanticBg(string attrs)
    {
        var dc = OpadParser.ExtractAttribute(attrs, "data-color");
        if (!string.IsNullOrWhiteSpace(dc))
            return SemanticColorHelper.Parse(dc);

        var style = OpadParser.ExtractAttribute(attrs, "style");
        if (string.IsNullOrWhiteSpace(style)) return null;

        var bg = OpadParser.ExtractCssProperty(style, "background-color") ??
                 OpadParser.ExtractCssProperty(style, "background");
        return SemanticColorHelper.Parse(bg);
    }

    private static string CollapseWhitespace(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var sb = new StringBuilder(text.Length);
        bool prevSpace = false;
        foreach (char c in text)
        {
            if (c is '\r' or '\n' or '\t' or ' ')
            {
                if (!prevSpace)
                {
                    sb.Append(' ');
                    prevSpace = true;
                }
            }
            else if (c == '\u00A0')
            {
                sb.Append(' ');
                prevSpace = true;
            }
            else
            {
                sb.Append(c);
                prevSpace = false;
            }
        }
        return sb.ToString();
    }

    private static List<OpadInline> TrimInlineWhitespace(List<OpadInline> inlines)
    {
        if (inlines.Count == 0) return inlines;

        if (inlines[0] is TextRun first)
        {
            var t = first.Text.TrimStart();
            if (t.Length == 0) inlines.RemoveAt(0);
            else inlines[0] = first with { Text = t };
        }

        if (inlines.Count > 0 && inlines[^1] is TextRun last)
        {
            var t = last.Text.TrimEnd();
            if (t.Length == 0) inlines.RemoveAt(inlines.Count - 1);
            else inlines[^1] = last with { Text = t };
        }

        return inlines;
    }

    [GeneratedRegex(@"<(script|style|svg|button|head|noscript|iframe)\b[^>]*>.*?</\1>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex IgnoredSubtreeRegex();

    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex HtmlCommentRegex();
}
