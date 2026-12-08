using System.Text;
using OmniPad.Core.Model;

namespace OmniPad.Core.Export;

public static class StandaloneHtmlExporter
{
    public static string ExportDocument(OpadDocument document, string? fallbackTitle = null, bool preferDarkTheme = true)
    {
        string title = document.InferTitle() ?? fallbackTitle ?? "OmniPad Dokument";
        var body = new StringBuilder();
        RenderBlocks(document.Blocks, body);

        string themeAttr = preferDarkTheme ? "dark" : "light";

        return $$"""
<!DOCTYPE html>
<html lang="cs" data-theme="{{themeAttr}}">
<head>
  <meta charset="UTF-8" />
  <meta name="viewport" content="width=device-width, initial-scale=1.0" />
  <title>{{EscapeHtml(title)}}</title>
  <style>
    :root {
      --bg: #FFFFFF;
      --surface: #F8F9FB;
      --border: #DCE1E9;
      --text: #14181F;
      --muted: #5B6577;
      --accent: #0284C7;
      --hl-yellow: #FEF08A;
      --hl-green: #DCFCE7;
      --hl-blue: #E0F2FE;
      --hl-red: #FFE4E6;
      --hl-purple: #F3E8FF;
      --hl-orange: #FFEDD5;
      --hl-pink: #FCE7F3;
      --hl-gray: #E5E7EB;
      --fg-yellow: #A16207;
      --fg-green: #15803D;
      --fg-blue: #0369A1;
      --fg-red: #BE123C;
      --fg-purple: #7E22CE;
      --fg-orange: #C2410C;
      --fg-pink: #BE185D;
      --fg-gray: #4B5563;
    }
    html[data-theme="dark"] {
      --bg: #16191F;
      --surface: #1E222B;
      --border: #2A303C;
      --text: #ECEFF4;
      --muted: #8A93A5;
      --accent: #38BDF8;
      --hl-yellow: #4A3B12;
      --hl-green: #163826;
      --hl-blue: #143447;
      --hl-red: #461A24;
      --hl-purple: #331F4A;
      --hl-orange: #4A2912;
      --hl-pink: #4A1936;
      --hl-gray: #2D3340;
      --fg-yellow: #FACC15;
      --fg-green: #4ADE80;
      --fg-blue: #38BDF8;
      --fg-red: #FB7185;
      --fg-purple: #C084FC;
      --fg-orange: #FB923C;
      --fg-pink: #F472B6;
      --fg-gray: #9CA3AF;
    }
    @media print {
      html, html[data-theme="dark"] {
        --bg: #FFFFFF;
        --surface: #F8F9FB;
        --border: #D0D7DE;
        --text: #111111;
        --muted: #555555;
        --accent: #0284C7;
        --hl-yellow: #FEF08A;
        --hl-green: #DCFCE7;
        --hl-blue: #E0F2FE;
        --hl-red: #FFE4E6;
        --hl-purple: #F3E8FF;
      }
      body { padding: 0; }
    }
    * { box-sizing: border-box; }
    body {
      margin: 0;
      padding: 40px 24px 72px;
      background: var(--bg);
      color: var(--text);
      font-family: 'Segoe UI Variable Text', 'Segoe UI', system-ui, -apple-system, sans-serif;
      font-size: 15.5px;
      line-height: 1.65;
    }
    main { max-width: 740px; margin: 0 auto; }
    h1, h2, h3, h4 { line-height: 1.3; margin: 1.35em 0 0.5em; font-weight: 650; }
    h1 { font-size: 26px; padding-bottom: 8px; border-bottom: 1px solid var(--border); margin-top: 0; }
    h2 { font-size: 20px; }
    h3 { font-size: 16.5px; }
    h4 { font-size: 15px; color: var(--muted); }
    p { margin: 0 0 12px; }
    a { color: var(--accent); text-decoration: underline; text-underline-offset: 2px; }
    code {
      font-family: 'Cascadia Mono', 'Cascadia Code', Consolas, monospace;
      font-size: 13.5px;
      background: var(--surface);
      border: 1px solid var(--border);
      border-radius: 3px;
      padding: 1px 5px;
    }
    pre {
      background: var(--surface);
      border: 1px solid var(--border);
      border-radius: 6px;
      padding: 12px 16px;
      overflow-x: auto;
      margin: 12px 0;
    }
    pre code { background: none; border: none; padding: 0; font-size: 13.5px; line-height: 1.55; }
    mark { background: var(--hl-yellow); color: inherit; border-radius: 3px; padding: 1px 4px; }
    mark[data-color="green"] { background: var(--hl-green); }
    mark[data-color="blue"] { background: var(--hl-blue); }
    mark[data-color="red"] { background: var(--hl-red); }
    mark[data-color="purple"] { background: var(--hl-purple); }
    mark[data-color="orange"] { background: var(--hl-orange); }
    mark[data-color="pink"] { background: var(--hl-pink); }
    mark[data-color="gray"] { background: var(--hl-gray); }
    span[data-color="yellow"] { color: var(--fg-yellow); }
    span[data-color="green"] { color: var(--fg-green); }
    span[data-color="blue"] { color: var(--fg-blue); }
    span[data-color="red"] { color: var(--fg-red); }
    span[data-color="purple"] { color: var(--fg-purple); }
    span[data-color="orange"] { color: var(--fg-orange); }
    span[data-color="pink"] { color: var(--fg-pink); }
    span[data-color="gray"] { color: var(--fg-gray); }
    blockquote {
      margin: 12px 0;
      padding: 8px 14px;
      border-left: 3px solid var(--border);
      color: var(--muted);
      background: var(--surface);
      border-radius: 0 6px 6px 0;
    }
    blockquote p:last-child, .callout p:last-child { margin-bottom: 0; }
    .callout {
      margin: 14px 0;
      padding: 12px 16px;
      border-radius: 6px;
      border: 1px solid var(--border);
      border-left: 3px solid var(--accent);
      background: var(--surface);
    }
    .callout-title { font-weight: 650; margin-bottom: 6px; display: flex; align-items: center; gap: 6px; }
    .callout-note { border-left-color: #38BDF8; }
    .callout-tip { border-left-color: #22C55E; }
    .callout-warning { border-left-color: #EAB308; }
    .callout-important { border-left-color: #A855F7; }
    .callout-caution { border-left-color: #F43F5E; }
    ul, ol { margin: 8px 0 12px; padding-left: 24px; }
    li { margin: 4px 0; }
    .task-list { list-style: none; padding-left: 4px; }
    .task-item { display: flex; align-items: baseline; gap: 8px; }
    .task-done { opacity: 0.65; text-decoration: line-through; }
    hr { border: none; border-top: 1px solid var(--border); margin: 20px 0; }
    table { width: 100%; border-collapse: collapse; margin: 14px 0; font-size: 14.5px; }
    th, td { border: 1px solid var(--border); padding: 8px 12px; text-align: left; }
    th { background: var(--surface); font-weight: 600; }
  </style>
</head>
<body>
  <main>
{{body}}  </main>
</body>
</html>
""";
    }

    public static string ExportBodyFragment(IEnumerable<OpadBlock> blocks)
    {
        var sb = new StringBuilder();
        RenderBlocks(blocks, sb);
        return sb.ToString();
    }

    private static void RenderBlocks(IEnumerable<OpadBlock> blocks, StringBuilder sb)
    {
        foreach (var block in blocks)
        {
            switch (block)
            {
                case HeadingBlock h:
                    int lvl = Math.Clamp(h.Level, 1, 4);
                    sb.Append("<h").Append(lvl).Append('>');
                    RenderInlines(h.Inlines, sb);
                    sb.Append("</h").Append(lvl).AppendLine(">");
                    break;

                case ParagraphBlock p:
                    sb.Append("<p>");
                    RenderInlines(p.Inlines, sb);
                    sb.AppendLine("</p>");
                    break;

                case BulletListBlock bl:
                    RenderBulletList(bl.Items, sb);
                    break;

                case OrderedListBlock ol:
                    RenderOrderedList(ol.Items, ol.StartNumber, sb);
                    break;

                case TaskListBlock tl:
                    sb.AppendLine("<ul class=\"task-list\">");
                    foreach (var item in tl.Items)
                    {
                        sb.Append("<li class=\"task-item\"><input type=\"checkbox\" disabled");
                        if (item.IsChecked) sb.Append(" checked");
                        sb.Append(" /><span");
                        if (item.IsChecked) sb.Append(" class=\"task-done\"");
                        sb.Append('>');
                        RenderInlines(item.Inlines, sb);
                        sb.AppendLine("</span></li>");
                    }
                    sb.AppendLine("</ul>");
                    break;

                case CodeBlock cb:
                    sb.Append("<pre><code");
                    if (!string.IsNullOrWhiteSpace(cb.Language))
                        sb.Append(" class=\"language-").Append(EscapeHtml(cb.Language)).Append('"');
                    sb.Append('>');
                    sb.Append(EscapeHtml(cb.Code));
                    sb.AppendLine("</code></pre>");
                    break;

                case QuoteBlock qb:
                    sb.AppendLine("<blockquote>");
                    RenderBlocks(qb.Blocks, sb);
                    sb.AppendLine("</blockquote>");
                    break;

                case CalloutBlock co:
                    string cls = co.Kind.ToAlertTag().ToLowerInvariant();
                    string title = string.IsNullOrWhiteSpace(co.Title)
                        ? co.Kind.ToDefaultCzechTitle()
                        : co.Title;
                    sb.Append("<div class=\"callout callout-").Append(cls).AppendLine("\">");
                    sb.Append("<div class=\"callout-title\"><span>")
                      .Append(EscapeHtml(co.Kind.ToIconGlyph()))
                      .Append("</span><span>")
                      .Append(EscapeHtml(title))
                      .AppendLine("</span></div>");
                    RenderBlocks(co.Blocks, sb);
                    sb.AppendLine("</div>");
                    break;

                case DividerBlock:
                    sb.AppendLine("<hr />");
                    break;

                case TableBlock tb:
                    RenderTable(tb, sb);
                    break;
            }
        }
    }

    private static void RenderBulletList(List<ListItem> items, StringBuilder sb)
    {
        sb.AppendLine("<ul>");
        foreach (var item in items)
        {
            sb.Append("<li>");
            RenderInlines(item.Inlines, sb);
            if (item.Children is { Count: > 0 })
                RenderBlocks(item.Children, sb);
            sb.AppendLine("</li>");
        }
        sb.AppendLine("</ul>");
    }

    private static void RenderOrderedList(List<ListItem> items, int startNumber, StringBuilder sb)
    {
        sb.Append(startNumber == 1 ? "<ol>\n" : $"<ol start=\"{startNumber}\">\n");
        foreach (var item in items)
        {
            sb.Append("<li>");
            RenderInlines(item.Inlines, sb);
            if (item.Children is { Count: > 0 })
                RenderBlocks(item.Children, sb);
            sb.AppendLine("</li>");
        }
        sb.AppendLine("</ol>");
    }

    private static void RenderTable(TableBlock tb, StringBuilder sb)
    {
        if (tb.Rows.Count == 0) return;
        sb.AppendLine("<table>");
        for (int r = 0; r < tb.Rows.Count; r++)
        {
            bool isHeader = tb.HasHeader && r == 0;
            if (isHeader) sb.AppendLine("<thead>");
            else if (tb.HasHeader && r == 1) sb.AppendLine("<tbody>");
            else if (!tb.HasHeader && r == 0) sb.AppendLine("<tbody>");

            sb.Append("<tr>");
            var row = tb.Rows[r];
            for (int c = 0; c < row.Count; c++)
            {
                string tag = isHeader ? "th" : "td";
                var align = c < tb.Alignments.Count ? tb.Alignments[c] : TableAlignment.None;
                string style = align switch
                {
                    TableAlignment.Center => " style=\"text-align:center\"",
                    TableAlignment.Right => " style=\"text-align:right\"",
                    TableAlignment.Left => " style=\"text-align:left\"",
                    _ => ""
                };
                sb.Append('<').Append(tag).Append(style).Append('>');
                RenderInlines(row[c], sb);
                sb.Append("</").Append(tag).Append('>');
            }
            sb.AppendLine("</tr>");

            if (isHeader) sb.AppendLine("</thead>");
        }
        if (!tb.HasHeader || tb.Rows.Count > 1)
            sb.AppendLine("</tbody>");
        sb.AppendLine("</table>");
    }

    private static void RenderInlines(IEnumerable<OpadInline> inlines, StringBuilder sb)
    {
        foreach (var inline in InlineNormalizer.Coalesce(inlines))
        {
            if (inline is LineBreakInline)
            {
                sb.Append("<br />");
                continue;
            }

            if (inline is not TextRun run) continue;

            bool hasLink = !string.IsNullOrWhiteSpace(run.LinkUrl);
            if (hasLink)
                sb.Append("<a href=\"").Append(EscapeHtml(run.LinkUrl!)).Append("\">");
            if (run.TextColor.HasValue)
                sb.Append("<span data-color=\"").Append(run.TextColor.Value.ToCanonicalName()).Append("\">");
            if (run.HighlightColor.HasValue)
            {
                if (run.HighlightColor.Value == SemanticColor.Yellow) sb.Append("<mark>");
                else sb.Append("<mark data-color=\"").Append(run.HighlightColor.Value.ToCanonicalName()).Append("\">");
            }
            if (run.Marks.HasFlag(InlineMarks.Underline)) sb.Append("<u>");
            if (run.Marks.HasFlag(InlineMarks.Strikethrough)) sb.Append("<s>");
            if (run.Marks.HasFlag(InlineMarks.Bold)) sb.Append("<strong>");
            if (run.Marks.HasFlag(InlineMarks.Italic)) sb.Append("<em>");
            if (run.Marks.HasFlag(InlineMarks.Code)) sb.Append("<code>");

            sb.Append(EscapeHtml(run.Text));

            if (run.Marks.HasFlag(InlineMarks.Code)) sb.Append("</code>");
            if (run.Marks.HasFlag(InlineMarks.Italic)) sb.Append("</em>");
            if (run.Marks.HasFlag(InlineMarks.Bold)) sb.Append("</strong>");
            if (run.Marks.HasFlag(InlineMarks.Strikethrough)) sb.Append("</s>");
            if (run.Marks.HasFlag(InlineMarks.Underline)) sb.Append("</u>");
            if (run.HighlightColor.HasValue) sb.Append("</mark>");
            if (run.TextColor.HasValue) sb.Append("</span>");
            if (hasLink) sb.Append("</a>");
        }
    }

    private static string EscapeHtml(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        return text
            .Replace("&", "&amp;")
            .Replace("<", "&lt;")
            .Replace(">", "&gt;")
            .Replace("\"", "&quot;")
            .Replace("'", "&#39;");
    }
}
