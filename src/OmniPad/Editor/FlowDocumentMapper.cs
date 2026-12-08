using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using OmniPad.Core.Model;

namespace OmniPad.Editor;

public sealed record OutlineItem(int Level, string Text, Paragraph TargetParagraph)
{
    public Thickness IndentMargin => Level switch
    {
        1 => new Thickness(0, 2, 0, 2),
        2 => new Thickness(12, 1, 0, 1),
        _ => new Thickness(24, 1, 0, 1)
    };

    public FontWeight ItemFontWeight => Level == 1 ? FontWeights.SemiBold : FontWeights.Normal;
    public double ItemFontSize => Level == 1 ? 12.5 : 12;
}

public static class FlowDocumentMapper
{
    public static readonly FontFamily UiFont = new("Segoe UI Variable Text, Segoe UI, Arial");
    public static readonly FontFamily DisplayFont = new("Segoe UI Variable Display, Segoe UI, Arial");
    public static readonly FontFamily MonoFont = new("Cascadia Mono, Cascadia Code, Consolas, Courier New");

    public static FlowDocument ToFlowDocument(
        OpadDocument doc,
        double baseFontSize,
        Action? onDocumentMutated = null,
        Action<string>? onLinkActivated = null)
    {
        var flow = CreateBaseFlowDocument(baseFontSize);
        var blocks = CreateFlowBlocks(doc.Blocks, baseFontSize, onDocumentMutated, onLinkActivated);

        if (blocks.Count == 0)
            blocks.Add(CreateStyledParagraph(OmniBlockKind.Normal, baseFontSize));

        foreach (var block in blocks)
            flow.Blocks.Add(block);

        return flow;
    }

    public static FlowDocument CreateBaseFlowDocument(double baseFontSize)
    {
        var flow = new FlowDocument
        {
            FontFamily = UiFont,
            FontSize = baseFontSize,
            LineHeight = Math.Round(baseFontSize * 1.62, 1),
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            PagePadding = new Thickness(0),
            TextAlignment = TextAlignment.Left
        };
        flow.SetResourceReference(TextElement.ForegroundProperty, "TextPrimaryBrush");
        return flow;
    }

    public static List<Block> CreateFlowBlocks(
        IEnumerable<OpadBlock> astBlocks,
        double baseFontSize,
        Action? onDocumentMutated = null,
        Action<string>? onLinkActivated = null)
    {
        var result = new List<Block>();
        foreach (var astBlock in astBlocks)
        {
            switch (astBlock)
            {
                case HeadingBlock h:
                    var kind = h.Level switch
                    {
                        1 => OmniBlockKind.H1,
                        2 => OmniBlockKind.H2,
                        3 => OmniBlockKind.H3,
                        _ => OmniBlockKind.H4
                    };
                    var hp = CreateStyledParagraph(kind, baseFontSize);
                    AppendInlines(hp.Inlines, h.Inlines, baseFontSize, onLinkActivated);
                    result.Add(hp);
                    break;

                case ParagraphBlock p:
                    var pp = CreateStyledParagraph(OmniBlockKind.Normal, baseFontSize);
                    AppendInlines(pp.Inlines, p.Inlines, baseFontSize, onLinkActivated);
                    result.Add(pp);
                    break;

                case BulletListBlock bl:
                    result.Add(CreateBulletList(bl, baseFontSize, onDocumentMutated, onLinkActivated));
                    break;

                case OrderedListBlock ol:
                    result.Add(CreateOrderedList(ol, baseFontSize, onDocumentMutated, onLinkActivated));
                    break;

                case TaskListBlock tl:
                    foreach (var task in tl.Items)
                        result.Add(CreateTaskParagraph(task.IsChecked, task.Inlines, baseFontSize, onDocumentMutated, onLinkActivated));
                    break;

                case CodeBlock cb:
                    result.Add(CreateCodeSection(cb.Code, cb.Language, baseFontSize));
                    break;

                case QuoteBlock qb:
                    result.Add(CreateQuoteSection(qb.Blocks, baseFontSize, onDocumentMutated, onLinkActivated));
                    break;

                case CalloutBlock co:
                    result.Add(CreateCalloutSection(co.Kind, co.Title, co.Blocks, baseFontSize, onDocumentMutated, onLinkActivated));
                    break;

                case DividerBlock:
                    result.Add(CreateDividerParagraph());
                    break;

                case TableBlock tb:
                    result.Add(CreateTable(tb, baseFontSize, onLinkActivated));
                    break;
            }
        }
        return result;
    }

    public static Paragraph CreateStyledParagraph(OmniBlockKind kind, double baseFontSize)
    {
        var p = new Paragraph();
        ApplyParagraphStyle(p, kind, baseFontSize);
        return p;
    }

    public static void ApplyParagraphStyle(Paragraph p, OmniBlockKind kind, double baseFontSize)
    {
        OmniSemantic.SetBlockKind(p, kind);
        p.ClearValue(Paragraph.BorderBrushProperty);
        p.ClearValue(Paragraph.BorderThicknessProperty);
        p.ClearValue(Paragraph.PaddingProperty);
        p.ClearValue(TextElement.ForegroundProperty);
        p.ClearValue(TextElement.FontStyleProperty);
        p.ClearValue(TextElement.FontFamilyProperty);

        switch (kind)
        {
            case OmniBlockKind.H1:
                p.FontFamily = DisplayFont;
                p.FontSize = Math.Round(baseFontSize * 1.68, 1);
                p.FontWeight = FontWeights.Bold;
                p.LineHeight = Math.Round(baseFontSize * 2.05, 1);
                p.Margin = new Thickness(0, 18, 0, 10);
                p.Padding = new Thickness(0, 0, 0, 6);
                p.BorderThickness = new Thickness(0, 0, 0, 1);
                p.SetResourceReference(Paragraph.BorderBrushProperty, "BorderBrush");
                break;

            case OmniBlockKind.H2:
                p.FontFamily = DisplayFont;
                p.FontSize = Math.Round(baseFontSize * 1.32, 1);
                p.FontWeight = FontWeights.SemiBold;
                p.LineHeight = Math.Round(baseFontSize * 1.72, 1);
                p.Margin = new Thickness(0, 18, 0, 7);
                break;

            case OmniBlockKind.H3:
                p.FontFamily = UiFont;
                p.FontSize = Math.Round(baseFontSize * 1.10, 1);
                p.FontWeight = FontWeights.SemiBold;
                p.LineHeight = Math.Round(baseFontSize * 1.50, 1);
                p.Margin = new Thickness(0, 14, 0, 5);
                break;

            case OmniBlockKind.H4:
                p.FontFamily = UiFont;
                p.FontSize = baseFontSize;
                p.FontWeight = FontWeights.SemiBold;
                p.LineHeight = Math.Round(baseFontSize * 1.45, 1);
                p.Margin = new Thickness(0, 10, 0, 4);
                p.SetResourceReference(TextElement.ForegroundProperty, "TextSecondaryBrush");
                break;

            case OmniBlockKind.TaskItem:
                p.FontFamily = UiFont;
                p.FontSize = baseFontSize;
                p.FontWeight = FontWeights.Normal;
                p.LineHeight = Math.Round(baseFontSize * 1.62, 1);
                p.Margin = new Thickness(2, 3, 0, 3);
                break;

            case OmniBlockKind.Divider:
                p.Margin = new Thickness(0, 14, 0, 14);
                p.Padding = new Thickness(0);
                p.FontSize = 2;
                p.LineHeight = 2;
                p.BorderThickness = new Thickness(0, 0, 0, 1.5);
                p.SetResourceReference(Paragraph.BorderBrushProperty, "BorderBrush");
                break;

            default:
                p.FontFamily = UiFont;
                p.FontSize = baseFontSize;
                p.FontWeight = FontWeights.Normal;
                p.LineHeight = Math.Round(baseFontSize * 1.62, 1);
                p.Margin = new Thickness(0, 0, 0, 10);
                break;
        }
    }

    public static Paragraph CreateTaskParagraph(
        bool isChecked,
        IEnumerable<OpadInline> inlines,
        double baseFontSize,
        Action? onDocumentMutated,
        Action<string>? onLinkActivated)
    {
        var p = CreateStyledParagraph(OmniBlockKind.TaskItem, baseFontSize);
        OmniSemantic.SetTaskChecked(p, isChecked);

        var cbContainer = CreateTaskCheckBoxContainer(p, isChecked, onDocumentMutated);
        p.Inlines.Add(cbContainer);
        AppendInlines(p.Inlines, inlines, baseFontSize, onLinkActivated);
        ApplyTaskCheckedVisuals(p, isChecked);
        return p;
    }

    public static InlineUIContainer CreateTaskCheckBoxContainer(
        Paragraph hostParagraph,
        bool isChecked,
        Action? onDocumentMutated)
    {
        var cb = new CheckBox
        {
            IsChecked = isChecked,
            Focusable = false
        };
        cb.SetResourceReference(FrameworkElement.StyleProperty, "DocumentTaskCheckBoxStyle");

        void OnToggle(object sender, RoutedEventArgs e)
        {
            bool nowChecked = cb.IsChecked == true;
            OmniSemantic.SetTaskChecked(hostParagraph, nowChecked);
            ApplyTaskCheckedVisuals(hostParagraph, nowChecked);
            onDocumentMutated?.Invoke();
        }

        cb.Checked += OnToggle;
        cb.Unchecked += OnToggle;

        return new InlineUIContainer(cb)
        {
            BaselineAlignment = BaselineAlignment.Center
        };
    }

    public static void ApplyTaskCheckedVisuals(Paragraph taskParagraph, bool isChecked)
    {
        if (isChecked)
        {
            taskParagraph.SetResourceReference(TextElement.ForegroundProperty, "TextSecondaryBrush");
            taskParagraph.TextDecorations = TextDecorations.Strikethrough;
        }
        else
        {
            taskParagraph.ClearValue(TextElement.ForegroundProperty);
            taskParagraph.TextDecorations = null;
        }
    }

    public static Paragraph CreateDividerParagraph()
    {
        var p = CreateStyledParagraph(OmniBlockKind.Divider, 15.5);
        return p;
    }

    public static Section CreateCodeSection(string code, string language, double baseFontSize)
    {
        var section = new Section
        {
            Margin = new Thickness(0, 10, 0, 12),
            Padding = new Thickness(14, 10, 14, 10),
            BorderThickness = new Thickness(1),
            FontFamily = MonoFont,
            FontSize = Math.Max(11.5, Math.Round(baseFontSize - 2.0, 1))
        };
        OmniSemantic.SetBlockKind(section, OmniBlockKind.CodeBlock);
        OmniSemantic.SetCodeLanguage(section, language ?? "");
        section.SetResourceReference(Section.BackgroundProperty, "CodeBlockBgBrush");
        section.SetResourceReference(Section.BorderBrushProperty, "BorderBrush");

        var lines = (code ?? "").Replace("\r\n", "\n").Split('\n');
        if (lines.Length == 0) lines = [""];

        foreach (var line in lines)
        {
            var lp = new Paragraph(new Run(line))
            {
                Margin = new Thickness(0),
                LineHeight = Math.Round((baseFontSize - 2.0) * 1.52, 1),
                FontFamily = MonoFont,
                FontSize = Math.Max(11.5, Math.Round(baseFontSize - 2.0, 1))
            };
            section.Blocks.Add(lp);
        }

        return section;
    }

    public static Section CreateQuoteSection(
        IEnumerable<OpadBlock> innerBlocks,
        double baseFontSize,
        Action? onDocumentMutated,
        Action<string>? onLinkActivated)
    {
        var section = new Section
        {
            Margin = new Thickness(0, 10, 0, 12),
            Padding = new Thickness(14, 8, 12, 8),
            BorderThickness = new Thickness(3, 0, 0, 0),
            FontStyle = FontStyles.Italic
        };
        OmniSemantic.SetBlockKind(section, OmniBlockKind.Quote);
        section.SetResourceReference(Section.BackgroundProperty, "QuoteBgBrush");
        section.SetResourceReference(Section.BorderBrushProperty, "BorderStrongBrush");
        section.SetResourceReference(TextElement.ForegroundProperty, "TextSecondaryBrush");

        var children = CreateFlowBlocks(innerBlocks, baseFontSize, onDocumentMutated, onLinkActivated);
        if (children.Count == 0)
            children.Add(CreateStyledParagraph(OmniBlockKind.Normal, baseFontSize));

        for (int i = 0; i < children.Count; i++)
        {
            if (children[i] is Paragraph p && i == children.Count - 1)
                p.Margin = new Thickness(0);
            section.Blocks.Add(children[i]);
        }

        return section;
    }

    public static Section CreateCalloutSection(
        CalloutKind kind,
        string? customTitle,
        IEnumerable<OpadBlock> innerBlocks,
        double baseFontSize,
        Action? onDocumentMutated,
        Action<string>? onLinkActivated)
    {
        var section = new Section
        {
            Margin = new Thickness(0, 12, 0, 14),
            Padding = new Thickness(14, 10, 14, 10),
            BorderThickness = new Thickness(3, 1, 1, 1)
        };
        OmniSemantic.SetBlockKind(section, OmniBlockKind.Callout);
        OmniSemantic.SetCalloutKind(section, kind);
        OmniSemantic.SetCalloutTitle(section, customTitle);

        var (bgKey, accentKey) = GetCalloutResourceKeys(kind);
        section.SetResourceReference(Section.BackgroundProperty, bgKey);
        section.SetResourceReference(Section.BorderBrushProperty, accentKey);

        string displayTitle = string.IsNullOrWhiteSpace(customTitle)
            ? kind.ToDefaultCzechTitle()
            : customTitle.Trim();

        var headerPara = new Paragraph(new Run($"{kind.ToIconGlyph()}  {displayTitle}"))
        {
            Margin = new Thickness(0, 0, 0, 6),
            FontWeight = FontWeights.SemiBold,
            FontSize = baseFontSize,
            LineHeight = Math.Round(baseFontSize * 1.4, 1)
        };
        OmniSemantic.SetIsCalloutHeader(headerPara, true);
        headerPara.SetResourceReference(TextElement.ForegroundProperty, accentKey);
        section.Blocks.Add(headerPara);

        var children = CreateFlowBlocks(innerBlocks, baseFontSize, onDocumentMutated, onLinkActivated);
        if (children.Count == 0)
            children.Add(CreateStyledParagraph(OmniBlockKind.Normal, baseFontSize));

        for (int i = 0; i < children.Count; i++)
        {
            if (children[i] is Paragraph p && i == children.Count - 1)
                p.Margin = new Thickness(0);
            section.Blocks.Add(children[i]);
        }

        return section;
    }

    private static List CreateBulletList(
        BulletListBlock bl,
        double baseFontSize,
        Action? onDocumentMutated,
        Action<string>? onLinkActivated)
    {
        var list = new List
        {
            MarkerStyle = TextMarkerStyle.Disc,
            Margin = new Thickness(0, 4, 0, 10),
            Padding = new Thickness(22, 0, 0, 0)
        };
        foreach (var item in bl.Items)
            list.ListItems.Add(CreateFlowListItem(item, baseFontSize, onDocumentMutated, onLinkActivated));
        return list;
    }

    private static List CreateOrderedList(
        OrderedListBlock ol,
        double baseFontSize,
        Action? onDocumentMutated,
        Action<string>? onLinkActivated)
    {
        var list = new List
        {
            MarkerStyle = TextMarkerStyle.Decimal,
            StartIndex = Math.Max(1, ol.StartNumber),
            Margin = new Thickness(0, 4, 0, 10),
            Padding = new Thickness(24, 0, 0, 0)
        };
        foreach (var item in ol.Items)
            list.ListItems.Add(CreateFlowListItem(item, baseFontSize, onDocumentMutated, onLinkActivated));
        return list;
    }

    private static System.Windows.Documents.ListItem CreateFlowListItem(
        Core.Model.ListItem item,
        double baseFontSize,
        Action? onDocumentMutated,
        Action<string>? onLinkActivated)
    {
        var li = new System.Windows.Documents.ListItem();
        var p = CreateStyledParagraph(OmniBlockKind.Normal, baseFontSize);
        p.Margin = new Thickness(0, 2, 0, 3);
        AppendInlines(p.Inlines, item.Inlines, baseFontSize, onLinkActivated);
        li.Blocks.Add(p);

        if (item.Children is { Count: > 0 })
        {
            foreach (var childBlock in CreateFlowBlocks(item.Children, baseFontSize, onDocumentMutated, onLinkActivated))
                li.Blocks.Add(childBlock);
        }

        return li;
    }

    public static Table CreateTable(TableBlock tb, double baseFontSize, Action<string>? onLinkActivated)
    {
        var table = new Table
        {
            CellSpacing = 0,
            Margin = new Thickness(0, 10, 0, 14),
            BorderThickness = new Thickness(1)
        };
        table.SetResourceReference(Table.BorderBrushProperty, "BorderBrush");
        OmniSemantic.SetHasTableHeader(table, tb.HasHeader);

        int cols = Math.Max(1, tb.Rows.Count > 0 ? tb.Rows.Max(r => r.Count) : 1);
        for (int c = 0; c < cols; c++)
            table.Columns.Add(new TableColumn());

        var rowGroup = new TableRowGroup();
        for (int r = 0; r < tb.Rows.Count; r++)
        {
            bool isHeader = tb.HasHeader && r == 0;
            var tr = new TableRow();
            if (isHeader)
                tr.SetResourceReference(TableRow.BackgroundProperty, "TableHeaderBgBrush");

            var astRow = tb.Rows[r];
            for (int c = 0; c < cols; c++)
            {
                var p = CreateStyledParagraph(OmniBlockKind.Normal, Math.Max(12, baseFontSize - 1));
                p.Margin = new Thickness(0);
                if (isHeader) p.FontWeight = FontWeights.SemiBold;

                var align = c < tb.Alignments.Count ? tb.Alignments[c] : TableAlignment.None;
                p.TextAlignment = align switch
                {
                    TableAlignment.Center => TextAlignment.Center,
                    TableAlignment.Right => TextAlignment.Right,
                    _ => TextAlignment.Left
                };

                if (c < astRow.Count)
                    AppendInlines(p.Inlines, astRow[c], Math.Max(12, baseFontSize - 1), onLinkActivated);

                var cell = new TableCell(p)
                {
                    Padding = new Thickness(10, 6, 10, 6),
                    BorderThickness = new Thickness(0.5)
                };
                cell.SetResourceReference(TableCell.BorderBrushProperty, "BorderBrush");
                tr.Cells.Add(cell);
            }
            rowGroup.Rows.Add(tr);
        }

        table.RowGroups.Add(rowGroup);
        return table;
    }

    public static void AppendInlines(
        InlineCollection target,
        IEnumerable<OpadInline> inlines,
        double baseFontSize,
        Action<string>? onLinkActivated)
    {
        foreach (var inline in InlineNormalizer.Coalesce(inlines))
        {
            if (inline is LineBreakInline)
            {
                target.Add(new LineBreak());
                continue;
            }

            if (inline is not TextRun run) continue;

            var wpfRun = CreateStyledRun(run, baseFontSize);

            if (!string.IsNullOrWhiteSpace(run.LinkUrl))
            {
                var link = new Hyperlink(wpfRun)
                {
                    ToolTip = $"{run.LinkUrl}\n(Ctrl+klik pro otevření)",
                    Cursor = Cursors.Hand
                };
                if (Uri.TryCreate(run.LinkUrl, UriKind.Absolute, out var uri))
                    link.NavigateUri = uri;
                else
                    link.Tag = run.LinkUrl;

                link.SetResourceReference(TextElement.ForegroundProperty, "AccentBrush");

                string capturedUrl = run.LinkUrl;
                link.PreviewMouseLeftButtonDown += (s, e) =>
                {
                    bool ctrlHeld = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
                    bool isReadOnly = FindAncestorRichTextBox(link)?.IsReadOnly == true;
                    if (ctrlHeld || isReadOnly)
                    {
                        onLinkActivated?.Invoke(capturedUrl);
                        e.Handled = true;
                    }
                };
                target.Add(link);
            }
            else
            {
                target.Add(wpfRun);
            }
        }
    }

    public static Run CreateStyledRun(TextRun run, double baseFontSize)
    {
        var r = new Run(run.Text);

        if (run.Marks.HasFlag(InlineMarks.Bold))
            r.FontWeight = FontWeights.Bold;
        if (run.Marks.HasFlag(InlineMarks.Italic))
            r.FontStyle = FontStyles.Italic;

        if (run.Marks.HasFlag(InlineMarks.Underline) || run.Marks.HasFlag(InlineMarks.Strikethrough))
        {
            var decs = new TextDecorationCollection();
            if (run.Marks.HasFlag(InlineMarks.Underline))
                decs.Add(TextDecorations.Underline);
            if (run.Marks.HasFlag(InlineMarks.Strikethrough))
                decs.Add(TextDecorations.Strikethrough);
            r.TextDecorations = decs;
        }

        if (run.Marks.HasFlag(InlineMarks.Code))
        {
            OmniSemantic.SetIsInlineCode(r, true);
            r.FontFamily = MonoFont;
            r.FontSize = Math.Max(11.5, Math.Round(baseFontSize - 1.5, 1));
            if (!run.HighlightColor.HasValue)
                r.SetResourceReference(TextElement.BackgroundProperty, "InlineCodeBgBrush");
        }

        if (run.HighlightColor.HasValue)
        {
            OmniSemantic.SetHighlightColor(r, run.HighlightColor.Value);
            r.SetResourceReference(TextElement.BackgroundProperty, GetHighlightResourceKey(run.HighlightColor.Value));
        }

        if (run.TextColor.HasValue)
        {
            OmniSemantic.SetTextColor(r, run.TextColor.Value);
            r.SetResourceReference(TextElement.ForegroundProperty, GetTextColorResourceKey(run.TextColor.Value));
        }

        return r;
    }

    public static string GetHighlightResourceKey(SemanticColor color) => $"Highlight_{color}";
    public static string GetTextColorResourceKey(SemanticColor color) => $"TextColor_{color}";

    public static SemanticColor? MatchHighlightBrushToSemanticColor(Color color)
    {
        foreach (SemanticColor sc in Enum.GetValues<SemanticColor>())
        {
            if (Application.Current?.TryFindResource(GetHighlightResourceKey(sc)) is SolidColorBrush b && b.Color == color)
                return sc;
        }
        return null;
    }

    public static SemanticColor? MatchTextBrushToSemanticColor(Color color)
    {
        foreach (SemanticColor sc in Enum.GetValues<SemanticColor>())
        {
            if (Application.Current?.TryFindResource(GetTextColorResourceKey(sc)) is SolidColorBrush b && b.Color == color)
                return sc;
        }
        return null;
    }

    public static (string BgKey, string AccentKey) GetCalloutResourceKeys(CalloutKind kind) => kind switch
    {
        CalloutKind.Tip => ("CalloutTipBg", "CalloutTipAccent"),
        CalloutKind.Warning => ("CalloutWarningBg", "CalloutWarningAccent"),
        CalloutKind.Important => ("CalloutImportantBg", "CalloutImportantAccent"),
        CalloutKind.Caution => ("CalloutCautionBg", "CalloutCautionAccent"),
        _ => ("CalloutNoteBg", "CalloutNoteAccent")
    };

    // ==================== FlowDocument -> OpadDocument (AST) ====================

    public static OpadDocument FromFlowDocument(FlowDocument flowDoc, DocumentMetadata? existingMetadata = null)
    {
        var blocks = ExtractBlocks(flowDoc.Blocks);
        if (blocks.Count == 0)
            blocks.Add(new ParagraphBlock([]));

        return new OpadDocument
        {
            Metadata = existingMetadata ?? new DocumentMetadata(),
            Blocks = blocks
        };
    }

    public static List<OpadBlock> ExtractBlocks(BlockCollection blockCollection)
    {
        var result = new List<OpadBlock>();
        var pendingTasks = new List<TaskItem>();

        void FlushTasks()
        {
            if (pendingTasks.Count > 0)
            {
                result.Add(new TaskListBlock(new List<TaskItem>(pendingTasks)));
                pendingTasks.Clear();
            }
        }

        foreach (var block in blockCollection)
        {
            if (block is Paragraph p)
            {
                var kind = OmniSemantic.GetBlockKind(p);

                // Task paragraph: verify it still has a checkbox (or was marked TaskItem with checkbox)
                if (kind == OmniBlockKind.TaskItem && TryExtractTaskParagraph(p, out var taskItem))
                {
                    pendingTasks.Add(taskItem);
                    continue;
                }

                FlushTasks();

                if (kind == OmniBlockKind.Divider)
                {
                    result.Add(DividerBlock.Instance);
                    continue;
                }

                var inlines = ExtractInlines(p.Inlines);
                switch (kind)
                {
                    case OmniBlockKind.H1: result.Add(new HeadingBlock(1, inlines)); break;
                    case OmniBlockKind.H2: result.Add(new HeadingBlock(2, inlines)); break;
                    case OmniBlockKind.H3: result.Add(new HeadingBlock(3, inlines)); break;
                    case OmniBlockKind.H4: result.Add(new HeadingBlock(4, inlines)); break;
                    default: result.Add(new ParagraphBlock(inlines)); break;
                }
            }
            else if (block is Section sec)
            {
                FlushTasks();
                var kind = OmniSemantic.GetBlockKind(sec);
                switch (kind)
                {
                    case OmniBlockKind.CodeBlock:
                        result.Add(ExtractCodeSection(sec));
                        break;
                    case OmniBlockKind.Callout:
                        result.Add(ExtractCalloutSection(sec));
                        break;
                    case OmniBlockKind.Quote:
                        result.Add(new QuoteBlock(ExtractBlocks(sec.Blocks)));
                        break;
                    default:
                        result.AddRange(ExtractBlocks(sec.Blocks));
                        break;
                }
            }
            else if (block is List list)
            {
                FlushTasks();
                bool isOrdered = list.MarkerStyle is TextMarkerStyle.Decimal or TextMarkerStyle.LowerLatin or TextMarkerStyle.UpperLatin or TextMarkerStyle.LowerRoman or TextMarkerStyle.UpperRoman;
                var items = new List<Core.Model.ListItem>();
                foreach (var li in list.ListItems)
                {
                    var itemInlines = new List<OpadInline>();
                    var nested = new List<OpadBlock>();
                    bool firstPara = true;
                    foreach (var liBlock in li.Blocks)
                    {
                        if (liBlock is Paragraph lp && firstPara)
                        {
                            itemInlines.AddRange(ExtractInlines(lp.Inlines));
                            firstPara = false;
                        }
                        else if (liBlock is List subList)
                        {
                            nested.AddRange(ExtractBlocksFromSingle(subList));
                        }
                        else if (liBlock is Paragraph extraPara)
                        {
                            var extra = ExtractInlines(extraPara.Inlines);
                            if (extra.Count > 0)
                            {
                                if (itemInlines.Count > 0) itemInlines.Add(LineBreakInline.Instance);
                                itemInlines.AddRange(extra);
                            }
                        }
                    }
                    items.Add(new Core.Model.ListItem(InlineNormalizer.Coalesce(itemInlines), nested.Count > 0 ? nested : null));
                }

                if (items.Count > 0)
                    result.Add(isOrdered ? new OrderedListBlock(items, Math.Max(1, list.StartIndex)) : new BulletListBlock(items));
            }
            else if (block is Table table)
            {
                FlushTasks();
                var tb = ExtractTable(table);
                if (tb is not null)
                    result.Add(tb);
            }
        }

        FlushTasks();
        return result;
    }

    private static List<OpadBlock> ExtractBlocksFromSingle(List list)
    {
        // Helper without mutating existing parent
        bool isOrdered = list.MarkerStyle is TextMarkerStyle.Decimal or TextMarkerStyle.LowerLatin or TextMarkerStyle.UpperLatin;
        var items = new List<Core.Model.ListItem>();
        foreach (var li in list.ListItems)
        {
            var inlines = new List<OpadInline>();
            var nested = new List<OpadBlock>();
            bool firstPara = true;
            foreach (var b in li.Blocks)
            {
                if (b is Paragraph lp && firstPara)
                {
                    inlines.AddRange(ExtractInlines(lp.Inlines));
                    firstPara = false;
                }
                else if (b is List subList)
                {
                    nested.AddRange(ExtractBlocksFromSingle(subList));
                }
            }
            items.Add(new Core.Model.ListItem(InlineNormalizer.Coalesce(inlines), nested.Count > 0 ? nested : null));
        }
        if (items.Count == 0) return [];
        return [isOrdered ? new OrderedListBlock(items, Math.Max(1, list.StartIndex)) : new BulletListBlock(items)];
    }

    private static bool TryExtractTaskParagraph(Paragraph p, out TaskItem taskItem)
    {
        bool? checkState = null;
        foreach (var inline in p.Inlines)
        {
            if (inline is InlineUIContainer uic && uic.Child is CheckBox cb)
            {
                checkState = cb.IsChecked == true;
                break;
            }
        }

        if (!checkState.HasValue)
        {
            taskItem = null!;
            return false;
        }

        var inlines = ExtractInlines(p.Inlines);
        taskItem = new TaskItem(checkState.Value, inlines);
        return true;
    }

    private static CodeBlock ExtractCodeSection(Section sec)
    {
        string lang = OmniSemantic.GetCodeLanguage(sec) ?? "";
        var lines = new List<string>();
        foreach (var b in sec.Blocks)
        {
            if (b is Paragraph p)
            {
                var tr = new TextRange(p.ContentStart, p.ContentEnd);
                lines.Add(tr.Text.Replace("\r\n", "\n").TrimEnd('\r', '\n'));
            }
        }
        return new CodeBlock(string.Join("\n", lines), lang);
    }

    private static CalloutBlock ExtractCalloutSection(Section sec)
    {
        var kind = OmniSemantic.GetCalloutKind(sec);
        string? title = OmniSemantic.GetCalloutTitle(sec);
        var bodyBlocks = new List<OpadBlock>();

        bool firstChecked = false;
        foreach (var b in sec.Blocks)
        {
            if (!firstChecked && b is Paragraph hp && OmniSemantic.GetIsCalloutHeader(hp))
            {
                firstChecked = true;
                string headerText = new TextRange(hp.ContentStart, hp.ContentEnd).Text.Trim();
                string glyph = kind.ToIconGlyph();
                if (headerText.StartsWith(glyph, StringComparison.Ordinal))
                    headerText = headerText[glyph.Length..].Trim();

                title = string.Equals(headerText, kind.ToDefaultCzechTitle(), StringComparison.OrdinalIgnoreCase)
                    ? null
                    : (string.IsNullOrWhiteSpace(headerText) ? null : headerText);
                continue;
            }

            firstChecked = true;
            // Extract inner block
            if (b is Paragraph p)
            {
                var inlines = ExtractInlines(p.Inlines);
                bodyBlocks.Add(new ParagraphBlock(inlines));
            }
            else if (b is List list)
            {
                bodyBlocks.AddRange(ExtractBlocksFromSingle(list));
            }
        }

        if (bodyBlocks.Count == 0)
            bodyBlocks.Add(new ParagraphBlock([]));

        return new CalloutBlock(kind, title, bodyBlocks);
    }

    private static TableBlock? ExtractTable(Table table)
    {
        var rows = new List<List<List<OpadInline>>>();
        var aligns = new List<TableAlignment>();

        foreach (var rg in table.RowGroups)
        {
            foreach (var tr in rg.Rows)
            {
                var astRow = new List<List<OpadInline>>();
                int colIdx = 0;
                foreach (var cell in tr.Cells)
                {
                    var cellInlines = new List<OpadInline>();
                    bool first = true;
                    foreach (var b in cell.Blocks)
                    {
                        if (b is Paragraph cp)
                        {
                            if (!first) cellInlines.Add(LineBreakInline.Instance);
                            cellInlines.AddRange(ExtractInlines(cp.Inlines));
                            first = false;

                            if (rows.Count == 0)
                            {
                                var al = cp.TextAlignment switch
                                {
                                    TextAlignment.Center => TableAlignment.Center,
                                    TextAlignment.Right => TableAlignment.Right,
                                    _ => TableAlignment.Left
                                };
                                aligns.Add(al);
                            }
                        }
                    }
                    astRow.Add(InlineNormalizer.Coalesce(cellInlines));
                    colIdx++;
                }
                rows.Add(astRow);
            }
        }

        if (rows.Count == 0) return null;
        return new TableBlock(rows, aligns, OmniSemantic.GetHasTableHeader(table));
    }

    public static List<OpadInline> ExtractInlines(InlineCollection inlines)
    {
        var result = new List<OpadInline>();
        ExtractInlinesRecursive(inlines, InlineMarks.None, null, null, null, result);
        return InlineNormalizer.Coalesce(result);
    }

    private static void ExtractInlinesRecursive(
        InlineCollection inlines,
        InlineMarks inheritedMarks,
        SemanticColor? inheritedTextColor,
        SemanticColor? inheritedHighlight,
        string? inheritedLink,
        List<OpadInline> output)
    {
        foreach (var inline in inlines)
        {
            if (inline is InlineUIContainer)
                continue; // skip task checkbox UI element

            if (inline is LineBreak)
            {
                output.Add(LineBreakInline.Instance);
                continue;
            }

            InlineMarks marks = inheritedMarks;
            if (inline is Bold || inline.FontWeight >= FontWeights.SemiBold)
                marks |= InlineMarks.Bold;
            if (inline is Italic || inline.FontStyle == FontStyles.Italic)
                marks |= InlineMarks.Italic;
            if (inline is Underline)
                marks |= InlineMarks.Underline;

            if (inline.TextDecorations is { Count: > 0 })
            {
                foreach (var td in inline.TextDecorations)
                {
                    if (td.Location == TextDecorationLocation.Underline) marks |= InlineMarks.Underline;
                    if (td.Location == TextDecorationLocation.Strikethrough) marks |= InlineMarks.Strikethrough;
                }
            }

            if (OmniSemantic.GetIsInlineCode(inline) ||
                (inline is Run codeRun && codeRun.FontFamily?.Source.Contains("Cascadia", StringComparison.OrdinalIgnoreCase) == true))
                marks |= InlineMarks.Code;

            SemanticColor? textColor = OmniSemantic.GetTextColor(inline) ?? inheritedTextColor;
            if (!textColor.HasValue && inline is Run fgRun && fgRun.ReadLocalValue(TextElement.ForegroundProperty) is SolidColorBrush fgBrush)
                textColor = MatchTextBrushToSemanticColor(fgBrush.Color);

            SemanticColor? highlight = OmniSemantic.GetHighlightColor(inline) ?? inheritedHighlight;
            if (!highlight.HasValue && inline is Run bgRun && bgRun.ReadLocalValue(TextElement.BackgroundProperty) is SolidColorBrush bgBrush)
                highlight = MatchHighlightBrushToSemanticColor(bgBrush.Color);

            string? linkUrl = inheritedLink;

            if (inline is Hyperlink hl)
            {
                linkUrl = hl.NavigateUri?.OriginalString ?? hl.Tag as string ?? inheritedLink;
                // Hyperlink default underline should not be persisted as explicit <u>
                marks &= ~InlineMarks.Underline;
            }

            if (inline is Run run)
            {
                if (!string.IsNullOrEmpty(run.Text))
                    output.Add(new TextRun(run.Text, marks, textColor, highlight, linkUrl));
            }
            else if (inline is Span span)
            {
                ExtractInlinesRecursive(span.Inlines, marks, textColor, highlight, linkUrl, output);
            }
        }
    }

    // ==================== Utilities: Outline, Styling Refresh, Word Count ====================

    public static List<OutlineItem> ExtractOutline(FlowDocument flowDoc)
    {
        var items = new List<OutlineItem>();
        foreach (var block in flowDoc.Blocks)
        {
            if (block is Paragraph p)
            {
                var kind = OmniSemantic.GetBlockKind(p);
                int level = kind switch
                {
                    OmniBlockKind.H1 => 1,
                    OmniBlockKind.H2 => 2,
                    OmniBlockKind.H3 => 3,
                    _ => 0
                };
                if (level > 0)
                {
                    string text = new TextRange(p.ContentStart, p.ContentEnd).Text.Trim();
                    if (!string.IsNullOrEmpty(text))
                        items.Add(new OutlineItem(level, text, p));
                }
            }
        }
        return items;
    }

    public static void RefreshFontScale(FlowDocument flowDoc, double baseFontSize)
    {
        flowDoc.FontSize = baseFontSize;
        flowDoc.LineHeight = Math.Round(baseFontSize * 1.62, 1);

        foreach (var block in flowDoc.Blocks)
        {
            RefreshBlockFontScale(block, baseFontSize);
        }
    }

    private static void RefreshBlockFontScale(Block block, double baseFontSize)
    {
        if (block is Paragraph p)
        {
            var kind = OmniSemantic.GetBlockKind(p);
            if (kind != OmniBlockKind.Divider)
                ApplyParagraphStyle(p, kind, baseFontSize);
            if (kind == OmniBlockKind.TaskItem)
                ApplyTaskCheckedVisuals(p, OmniSemantic.GetTaskChecked(p));
        }
        else if (block is Section sec)
        {
            var kind = OmniSemantic.GetBlockKind(sec);
            if (kind == OmniBlockKind.CodeBlock)
            {
                double codeSize = Math.Max(11.5, Math.Round(baseFontSize - 2.0, 1));
                sec.FontSize = codeSize;
                foreach (var child in sec.Blocks)
                {
                    if (child is Paragraph lp)
                    {
                        lp.FontSize = codeSize;
                        lp.LineHeight = Math.Round(codeSize * 1.52, 1);
                    }
                }
            }
            else
            {
                foreach (var child in sec.Blocks)
                {
                    if (child is Paragraph cp && OmniSemantic.GetIsCalloutHeader(cp))
                        cp.FontSize = baseFontSize;
                    else
                        RefreshBlockFontScale(child, baseFontSize);
                }
            }
        }
        else if (block is List list)
        {
            foreach (var li in list.ListItems)
                foreach (var child in li.Blocks)
                    RefreshBlockFontScale(child, baseFontSize);
        }
    }

    public static int CountWords(FlowDocument flowDoc)
    {
        string text = new TextRange(flowDoc.ContentStart, flowDoc.ContentEnd).Text;
        int words = 0;
        bool inWord = false;
        for (int i = 0; i < text.Length; i++)
        {
            if (char.IsWhiteSpace(text[i])) inWord = false;
            else if (!inWord) { inWord = true; words++; }
        }
        return words;
    }

    private static RichTextBox? FindAncestorRichTextBox(DependencyObject? start)
    {
        var current = start;
        while (current is not null)
        {
            if (current is RichTextBox rtb) return rtb;
            current = LogicalTreeHelper.GetParent(current);
        }
        return null;
    }
}
