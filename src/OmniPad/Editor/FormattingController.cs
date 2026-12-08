using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using OmniPad.Core.Model;

namespace OmniPad.Editor;

public sealed record SelectionFormatState(
    OmniBlockKind BlockKind,
    bool IsBold,
    bool IsItalic,
    bool IsUnderline,
    bool IsStrikethrough,
    bool IsInlineCode,
    SemanticColor? HighlightColor,
    SemanticColor? TextColor,
    bool IsInBulletList,
    bool IsInOrderedList,
    bool IsInTaskItem,
    bool IsInCodeBlock,
    string? ExistingLinkUrl);

public sealed class FormattingController
{
    private readonly OmniRichTextBox _editor;
    private readonly Func<double> _getBaseFontSize;
    private readonly Action _onMutated;
    private readonly Action<string> _onLinkActivated;

    public FormattingController(
        OmniRichTextBox editor,
        Func<double> getBaseFontSize,
        Action onMutated,
        Action<string> onLinkActivated)
    {
        _editor = editor;
        _getBaseFontSize = getBaseFontSize;
        _onMutated = onMutated;
        _onLinkActivated = onLinkActivated;
    }

    public SelectionFormatState GetSelectionState()
    {
        var sel = _editor.Selection;
        var para = sel.Start.Paragraph;
        var kind = para is not null ? OmniSemantic.GetBlockKind(para) : OmniBlockKind.Normal;
        bool inCode = FindAncestorSection(para, OmniBlockKind.CodeBlock) is not null;

        bool isBold = sel.GetPropertyValue(TextElement.FontWeightProperty) is FontWeight fw && fw >= FontWeights.SemiBold;
        bool isItalic = sel.GetPropertyValue(TextElement.FontStyleProperty) is FontStyle fs && fs == FontStyles.Italic;

        bool isUnderline = false;
        bool isStrike = false;
        if (sel.GetPropertyValue(Inline.TextDecorationsProperty) is TextDecorationCollection decs)
        {
            foreach (var d in decs)
            {
                if (d.Location == TextDecorationLocation.Underline) isUnderline = true;
                if (d.Location == TextDecorationLocation.Strikethrough) isStrike = true;
            }
        }

        bool isInlineCode = IsInlineCodeAt(sel);
        var hl = GetHighlightAt(sel);
        var fg = GetTextColorAt(sel);

        var list = FindAncestorList(para);
        bool isOrdered = list is not null && list.MarkerStyle == TextMarkerStyle.Decimal;
        bool isBullet = list is not null && !isOrdered;

        string? linkUrl = null;
        if (FindAncestorHyperlink(sel.Start.Parent) is Hyperlink link)
            linkUrl = link.NavigateUri?.OriginalString ?? link.Tag as string;

        return new SelectionFormatState(
            kind, isBold, isItalic, isUnderline, isStrike, isInlineCode,
            hl, fg, isBullet, isOrdered, kind == OmniBlockKind.TaskItem, inCode, linkUrl);
    }

    public void ToggleBold()
    {
        if (_editor.IsReadOnly) return;
        using (_editor.DeclareChangeBlock())
        {
            var state = GetSelectionState();
            _editor.Selection.ApplyPropertyValue(
                TextElement.FontWeightProperty,
                state.IsBold ? FontWeights.Normal : FontWeights.Bold);
        }
        _onMutated();
    }

    public void ToggleItalic()
    {
        if (_editor.IsReadOnly) return;
        using (_editor.DeclareChangeBlock())
        {
            var state = GetSelectionState();
            _editor.Selection.ApplyPropertyValue(
                TextElement.FontStyleProperty,
                state.IsItalic ? FontStyles.Normal : FontStyles.Italic);
        }
        _onMutated();
    }

    public void ToggleUnderline() => ToggleDecoration(TextDecorationLocation.Underline);

    public void ToggleStrikethrough() => ToggleDecoration(TextDecorationLocation.Strikethrough);

    private void ToggleDecoration(TextDecorationLocation location)
    {
        if (_editor.IsReadOnly) return;
        using (_editor.DeclareChangeBlock())
        {
            var state = GetSelectionState();
            bool hasU = state.IsUnderline;
            bool hasS = state.IsStrikethrough;

            if (location == TextDecorationLocation.Underline) hasU = !hasU;
            else if (location == TextDecorationLocation.Strikethrough) hasS = !hasS;

            var newDecs = new TextDecorationCollection();
            if (hasU) newDecs.Add(TextDecorations.Underline);
            if (hasS) newDecs.Add(TextDecorations.Strikethrough);

            _editor.Selection.ApplyPropertyValue(Inline.TextDecorationsProperty, newDecs);
        }
        _onMutated();
    }

    public void ToggleInlineCode()
    {
        if (_editor.IsReadOnly) return;
        using (_editor.DeclareChangeBlock())
        {
            var state = GetSelectionState();
            if (state.IsInlineCode)
            {
                _editor.Selection.ApplyPropertyValue(TextElement.FontFamilyProperty, FlowDocumentMapper.UiFont);
                _editor.Selection.ApplyPropertyValue(TextElement.FontSizeProperty, _getBaseFontSize());
                if (!state.HighlightColor.HasValue)
                    _editor.Selection.ApplyPropertyValue(TextElement.BackgroundProperty, null);

                foreach (var run in EnumerateSelectedRuns(_editor.Selection))
                {
                    OmniSemantic.SetIsInlineCode(run, false);
                    run.ClearValue(TextElement.FontFamilyProperty);
                    run.ClearValue(TextElement.FontSizeProperty);
                    if (!OmniSemantic.GetHighlightColor(run).HasValue)
                        run.ClearValue(TextElement.BackgroundProperty);
                }
            }
            else
            {
                _editor.Selection.ApplyPropertyValue(TextElement.FontFamilyProperty, FlowDocumentMapper.MonoFont);
                _editor.Selection.ApplyPropertyValue(TextElement.FontSizeProperty, Math.Max(11.5, Math.Round(_getBaseFontSize() - 1.5, 1)));
                if (!state.HighlightColor.HasValue && Application.Current.TryFindResource("InlineCodeBgBrush") is Brush bg)
                    _editor.Selection.ApplyPropertyValue(TextElement.BackgroundProperty, bg);

                foreach (var run in EnumerateSelectedRuns(_editor.Selection))
                {
                    OmniSemantic.SetIsInlineCode(run, true);
                    if (!OmniSemantic.GetHighlightColor(run).HasValue)
                        run.SetResourceReference(TextElement.BackgroundProperty, "InlineCodeBgBrush");
                }
            }
        }
        _onMutated();
    }

    public void ApplyHighlight(SemanticColor? color)
    {
        if (_editor.IsReadOnly) return;
        using (_editor.DeclareChangeBlock())
        {
            var state = GetSelectionState();
            // Clicking the same highlight color toggles it off for rapid workflow
            if (color.HasValue && state.HighlightColor == color && !_editor.Selection.IsEmpty)
                color = null;

            if (color.HasValue)
            {
                string key = FlowDocumentMapper.GetHighlightResourceKey(color.Value);
                if (Application.Current.TryFindResource(key) is Brush brush)
                    _editor.Selection.ApplyPropertyValue(TextElement.BackgroundProperty, brush);

                foreach (var run in EnumerateSelectedRuns(_editor.Selection))
                {
                    OmniSemantic.SetHighlightColor(run, color.Value);
                    run.SetResourceReference(TextElement.BackgroundProperty, key);
                }
            }
            else
            {
                if (state.IsInlineCode && Application.Current.TryFindResource("InlineCodeBgBrush") is Brush codeBg)
                    _editor.Selection.ApplyPropertyValue(TextElement.BackgroundProperty, codeBg);
                else
                    _editor.Selection.ApplyPropertyValue(TextElement.BackgroundProperty, null);

                foreach (var run in EnumerateSelectedRuns(_editor.Selection))
                {
                    OmniSemantic.SetHighlightColor(run, null);
                    if (OmniSemantic.GetIsInlineCode(run))
                        run.SetResourceReference(TextElement.BackgroundProperty, "InlineCodeBgBrush");
                    else
                        run.ClearValue(TextElement.BackgroundProperty);
                }
            }
        }
        _onMutated();
    }

    public void ApplyTextColor(SemanticColor? color)
    {
        if (_editor.IsReadOnly) return;
        using (_editor.DeclareChangeBlock())
        {
            if (color.HasValue)
            {
                string key = FlowDocumentMapper.GetTextColorResourceKey(color.Value);
                if (Application.Current.TryFindResource(key) is Brush brush)
                    _editor.Selection.ApplyPropertyValue(TextElement.ForegroundProperty, brush);

                foreach (var run in EnumerateSelectedRuns(_editor.Selection))
                {
                    OmniSemantic.SetTextColor(run, color.Value);
                    run.SetResourceReference(TextElement.ForegroundProperty, key);
                }
            }
            else
            {
                if (Application.Current.TryFindResource("TextPrimaryBrush") is Brush defaultFg)
                    _editor.Selection.ApplyPropertyValue(TextElement.ForegroundProperty, defaultFg);

                foreach (var run in EnumerateSelectedRuns(_editor.Selection))
                {
                    OmniSemantic.SetTextColor(run, null);
                    run.ClearValue(TextElement.ForegroundProperty);
                }
            }
        }
        _onMutated();
    }

    public void SetBlockStyle(OmniBlockKind targetKind)
    {
        if (_editor.IsReadOnly) return;
        var para = _editor.CaretPosition.Paragraph;
        if (para is null) return;

        using (_editor.DeclareChangeBlock())
        {
            // If paragraph was a task item, strip its checkbox first
            if (OmniSemantic.GetBlockKind(para) == OmniBlockKind.TaskItem)
                RemoveTaskCheckBoxFromParagraph(para);

            // Reset run-level FontSize/FontFamily/FontWeight overrides cleanly without invalid UnsetValue in TextRange
            bool isHeading = targetKind is OmniBlockKind.H1 or OmniBlockKind.H2 or OmniBlockKind.H3 or OmniBlockKind.H4;
            ClearInlineBlockStyleOverrides(para.Inlines, clearFontWeight: isHeading);

            FlowDocumentMapper.ApplyParagraphStyle(para, targetKind, _getBaseFontSize());
        }
        _onMutated();
    }

    private static void ClearInlineBlockStyleOverrides(InlineCollection inlines, bool clearFontWeight)
    {
        foreach (var inline in inlines)
        {
            if (!OmniSemantic.GetIsInlineCode(inline))
            {
                inline.ClearValue(TextElement.FontSizeProperty);
                inline.ClearValue(TextElement.FontFamilyProperty);
            }
            if (clearFontWeight)
                inline.ClearValue(TextElement.FontWeightProperty);

            if (inline is Span span)
                ClearInlineBlockStyleOverrides(span.Inlines, clearFontWeight);
        }
    }

    public void ToggleBulletList()
    {
        if (_editor.IsReadOnly) return;
        ConvertTaskToNormalIfNeeded();
        EditingCommands.ToggleBullets.Execute(null, _editor);
        NormalizeListsVisuals();
        _onMutated();
    }

    public void ToggleOrderedList()
    {
        if (_editor.IsReadOnly) return;
        ConvertTaskToNormalIfNeeded();
        EditingCommands.ToggleNumbering.Execute(null, _editor);
        NormalizeListsVisuals();
        _onMutated();
    }

    public void ToggleTaskItem()
    {
        if (_editor.IsReadOnly) return;
        var para = _editor.CaretPosition.Paragraph;
        if (para is null) return;

        using (_editor.DeclareChangeBlock())
        {
            if (OmniSemantic.GetBlockKind(para) == OmniBlockKind.TaskItem)
            {
                RemoveTaskCheckBoxFromParagraph(para);
                FlowDocumentMapper.ApplyParagraphStyle(para, OmniBlockKind.Normal, _getBaseFontSize());
            }
            else
            {
                // Exit list first if currently inside a bullet/ordered list
                if (FindAncestorList(para) is not null)
                {
                    EditingCommands.ToggleBullets.Execute(null, _editor);
                    para = _editor.CaretPosition.Paragraph;
                    if (para is null) return;
                }

                FlowDocumentMapper.ApplyParagraphStyle(para, OmniBlockKind.TaskItem, _getBaseFontSize());
                OmniSemantic.SetTaskChecked(para, false);
                var cbContainer = FlowDocumentMapper.CreateTaskCheckBoxContainer(para, false, _onMutated);
                if (para.Inlines.FirstInline is not null)
                    para.Inlines.InsertBefore(para.Inlines.FirstInline, cbContainer);
                else
                    para.Inlines.Add(cbContainer);

                _editor.CaretPosition = para.ContentEnd;
            }
        }
        _onMutated();
    }

    public void ToggleCurrentTaskCheckedState()
    {
        var para = _editor.CaretPosition.Paragraph;
        if (para is null || OmniSemantic.GetBlockKind(para) != OmniBlockKind.TaskItem)
            return;

        foreach (var inline in para.Inlines)
        {
            if (inline is InlineUIContainer uic && uic.Child is CheckBox cb)
            {
                cb.IsChecked = !(cb.IsChecked == true);
                return;
            }
        }
    }

    public void InsertCallout(CalloutKind kind, string? customTitle = null)
    {
        if (_editor.IsReadOnly) return;
        string selectedText = _editor.Selection.IsEmpty ? "" : _editor.Selection.Text.Trim();
        var bodyInlines = string.IsNullOrEmpty(selectedText)
            ? new List<OpadInline>()
            : [new TextRun(selectedText)];

        var section = FlowDocumentMapper.CreateCalloutSection(
            kind,
            customTitle,
            [new ParagraphBlock(bodyInlines)],
            _getBaseFontSize(),
            _onMutated,
            _onLinkActivated);

        InsertBlockAfterCurrent(section, focusLastBlockInside: true);
    }

    public void InsertCodeBlock(string language = "")
    {
        if (_editor.IsReadOnly) return;
        string selectedText = _editor.Selection.IsEmpty ? "" : _editor.Selection.Text.TrimEnd('\r', '\n');
        var section = FlowDocumentMapper.CreateCodeSection(selectedText, language, _getBaseFontSize());
        InsertBlockAfterCurrent(section, focusLastBlockInside: true);
    }

    public void InsertQuote()
    {
        if (_editor.IsReadOnly) return;
        string selectedText = _editor.Selection.IsEmpty ? "" : _editor.Selection.Text.Trim();
        var bodyInlines = string.IsNullOrEmpty(selectedText)
            ? new List<OpadInline>()
            : [new TextRun(selectedText)];

        var section = FlowDocumentMapper.CreateQuoteSection(
            [new ParagraphBlock(bodyInlines)],
            _getBaseFontSize(),
            _onMutated,
            _onLinkActivated);
        InsertBlockAfterCurrent(section, focusLastBlockInside: true);
    }

    public void InsertDivider()
    {
        if (_editor.IsReadOnly) return;
        var divider = FlowDocumentMapper.CreateDividerParagraph();
        var after = FlowDocumentMapper.CreateStyledParagraph(OmniBlockKind.Normal, _getBaseFontSize());

        using (_editor.DeclareChangeBlock())
        {
            var anchor = FindTopLevelBlock(_editor.CaretPosition.Paragraph);
            if (anchor is not null && anchor.Parent is FlowDocument fd)
            {
                fd.Blocks.InsertAfter(anchor, divider);
                fd.Blocks.InsertAfter(divider, after);
            }
            else
            {
                _editor.Document.Blocks.Add(divider);
                _editor.Document.Blocks.Add(after);
            }
            _editor.CaretPosition = after.ContentStart;
        }
        _onMutated();
    }

    public void InsertTable(int rows = 3, int cols = 3)
    {
        if (_editor.IsReadOnly) return;
        var astRows = new List<List<List<OpadInline>>>();
        for (int r = 0; r < rows; r++)
        {
            var row = new List<List<OpadInline>>();
            for (int c = 0; c < cols; c++)
            {
                row.Add(r == 0 ? [new TextRun($"Sloupec {c + 1}")] : []);
            }
            astRows.Add(row);
        }
        var alignments = Enumerable.Repeat(TableAlignment.Left, cols).ToList();
        var table = FlowDocumentMapper.CreateTable(new TableBlock(astRows, alignments, HasHeader: true), _getBaseFontSize(), _onLinkActivated);

        using (_editor.DeclareChangeBlock())
        {
            var anchor = FindTopLevelBlock(_editor.CaretPosition.Paragraph);
            var after = FlowDocumentMapper.CreateStyledParagraph(OmniBlockKind.Normal, _getBaseFontSize());
            if (anchor is not null && anchor.Parent is FlowDocument fd)
            {
                fd.Blocks.InsertAfter(anchor, table);
                fd.Blocks.InsertAfter(table, after);
            }
            else
            {
                _editor.Document.Blocks.Add(table);
                _editor.Document.Blocks.Add(after);
            }

            if (table.RowGroups.FirstOrDefault()?.Rows.FirstOrDefault()?.Cells.FirstOrDefault()?.Blocks.FirstBlock is Paragraph firstCellPara)
                _editor.CaretPosition = firstCellPara.ContentStart;
        }
        _onMutated();
    }

    public void InsertOrUpdateLink(string url, string? displayText)
    {
        if (_editor.IsReadOnly || string.IsNullOrWhiteSpace(url)) return;
        string normalizedUrl = url.Trim();
        if (!normalizedUrl.Contains("://", StringComparison.Ordinal) &&
            !normalizedUrl.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))
        {
            normalizedUrl = "https://" + normalizedUrl;
        }

        string label = string.IsNullOrWhiteSpace(displayText)
            ? (_editor.Selection.IsEmpty ? normalizedUrl : _editor.Selection.Text)
            : displayText.Trim();

        using (_editor.DeclareChangeBlock())
        {
            if (!_editor.Selection.IsEmpty)
                _editor.Selection.Text = "";

            var insertPos = _editor.CaretPosition.GetInsertionPosition(LogicalDirection.Forward);
            var run = new Run(label);
            var link = new Hyperlink(run, insertPos)
            {
                ToolTip = $"{normalizedUrl}\n(Ctrl+klik pro otevření)",
                Cursor = System.Windows.Input.Cursors.Hand
            };
            if (Uri.TryCreate(normalizedUrl, UriKind.Absolute, out var uri))
                link.NavigateUri = uri;
            else
                link.Tag = normalizedUrl;

            link.SetResourceReference(TextElement.ForegroundProperty, "AccentBrush");
            link.PreviewMouseLeftButtonDown += (s, e) =>
            {
                bool ctrlHeld = (System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Control) != 0;
                if (ctrlHeld || _editor.IsReadOnly)
                {
                    _onLinkActivated(normalizedUrl);
                    e.Handled = true;
                }
            };

            _editor.CaretPosition = link.ElementEnd;
        }
        _onMutated();
    }

    public void ClearFormatting()
    {
        if (_editor.IsReadOnly) return;
        using (_editor.DeclareChangeBlock())
        {
            var sel = _editor.Selection;
            if (!sel.IsEmpty)
            {
                sel.ClearAllProperties();
                foreach (var run in EnumerateSelectedRuns(sel))
                {
                    OmniSemantic.SetHighlightColor(run, null);
                    OmniSemantic.SetTextColor(run, null);
                    OmniSemantic.SetIsInlineCode(run, false);
                }
            }
            var para = sel.Start.Paragraph;
            if (para is not null && OmniSemantic.GetBlockKind(para) != OmniBlockKind.Normal)
            {
                if (OmniSemantic.GetBlockKind(para) == OmniBlockKind.TaskItem)
                    RemoveTaskCheckBoxFromParagraph(para);
                FlowDocumentMapper.ApplyParagraphStyle(para, OmniBlockKind.Normal, _getBaseFontSize());
            }
        }
        _onMutated();
    }

    public static void RebindSemanticBrushes(FlowDocument flowDoc)
    {
        foreach (var block in flowDoc.Blocks)
            RebindBlock(block);
    }

    private static void RebindBlock(Block block)
    {
        if (block is Paragraph p)
        {
            foreach (var inline in p.Inlines)
                RebindInline(inline);
        }
        else if (block is Section sec)
        {
            foreach (var child in sec.Blocks)
                RebindBlock(child);
        }
        else if (block is List list)
        {
            foreach (var li in list.ListItems)
                foreach (var child in li.Blocks)
                    RebindBlock(child);
        }
        else if (block is Table table)
        {
            foreach (var rg in table.RowGroups)
                foreach (var tr in rg.Rows)
                    foreach (var cell in tr.Cells)
                        foreach (var child in cell.Blocks)
                            RebindBlock(child);
        }
    }

    private static void RebindInline(Inline inline)
    {
        var hl = OmniSemantic.GetHighlightColor(inline);
        if (hl.HasValue)
            inline.SetResourceReference(TextElement.BackgroundProperty, FlowDocumentMapper.GetHighlightResourceKey(hl.Value));
        else if (OmniSemantic.GetIsInlineCode(inline))
            inline.SetResourceReference(TextElement.BackgroundProperty, "InlineCodeBgBrush");

        var fg = OmniSemantic.GetTextColor(inline);
        if (fg.HasValue)
            inline.SetResourceReference(TextElement.ForegroundProperty, FlowDocumentMapper.GetTextColorResourceKey(fg.Value));

        if (inline is Span span)
        {
            foreach (var child in span.Inlines)
                RebindInline(child);
        }
    }

    private void InsertBlockAfterCurrent(Section section, bool focusLastBlockInside)
    {
        using (_editor.DeclareChangeBlock())
        {
            if (!_editor.Selection.IsEmpty)
                _editor.Selection.Text = "";

            var currentPara = _editor.CaretPosition.Paragraph;
            var anchor = FindTopLevelBlock(currentPara);
            bool replaceEmptyCurrent = anchor is Paragraph ap &&
                                       OmniSemantic.GetBlockKind(ap) == OmniBlockKind.Normal &&
                                       string.IsNullOrWhiteSpace(new TextRange(ap.ContentStart, ap.ContentEnd).Text);

            if (anchor is not null && anchor.Parent is FlowDocument fd)
            {
                fd.Blocks.InsertAfter(anchor, section);
                if (replaceEmptyCurrent && fd.Blocks.Count > 1)
                    fd.Blocks.Remove(anchor);

                // Ensure there is always a normal paragraph after a section so the user never gets trapped
                if (section.NextBlock is null)
                    fd.Blocks.InsertAfter(section, FlowDocumentMapper.CreateStyledParagraph(OmniBlockKind.Normal, _getBaseFontSize()));
            }
            else
            {
                _editor.Document.Blocks.Add(section);
                _editor.Document.Blocks.Add(FlowDocumentMapper.CreateStyledParagraph(OmniBlockKind.Normal, _getBaseFontSize()));
            }

            if (focusLastBlockInside && section.Blocks.LastBlock is Paragraph target)
                _editor.CaretPosition = target.ContentEnd;
        }
        _onMutated();
    }

    private void ConvertTaskToNormalIfNeeded()
    {
        var para = _editor.CaretPosition.Paragraph;
        if (para is not null && OmniSemantic.GetBlockKind(para) == OmniBlockKind.TaskItem)
        {
            RemoveTaskCheckBoxFromParagraph(para);
            FlowDocumentMapper.ApplyParagraphStyle(para, OmniBlockKind.Normal, _getBaseFontSize());
        }
    }

    private void NormalizeListsVisuals()
    {
        var para = _editor.CaretPosition.Paragraph;
        var list = FindAncestorList(para);
        if (list is not null)
        {
            list.Margin = new Thickness(0, 4, 0, 10);
            list.Padding = new Thickness(24, 0, 0, 0);
        }
    }

    public static void RemoveTaskCheckBoxFromParagraph(Paragraph para)
    {
        var toRemove = para.Inlines.OfType<InlineUIContainer>().Where(u => u.Child is CheckBox).ToList();
        foreach (var item in toRemove)
            para.Inlines.Remove(item);

        OmniSemantic.SetTaskChecked(para, false);
        para.ClearValue(TextElement.ForegroundProperty);
        para.TextDecorations = null;
    }

    public static Section? FindAncestorSection(DependencyObject? start, OmniBlockKind? kindFilter = null)
    {
        var cur = start;
        while (cur is not null)
        {
            if (cur is Section sec && (!kindFilter.HasValue || OmniSemantic.GetBlockKind(sec) == kindFilter.Value))
                return sec;
            cur = LogicalTreeHelper.GetParent(cur);
        }
        return null;
    }

    public static List? FindAncestorList(DependencyObject? start)
    {
        var cur = start;
        while (cur is not null)
        {
            if (cur is List list) return list;
            cur = LogicalTreeHelper.GetParent(cur);
        }
        return null;
    }

    public static Hyperlink? FindAncestorHyperlink(DependencyObject? start)
    {
        var cur = start;
        while (cur is not null)
        {
            if (cur is Hyperlink hl) return hl;
            cur = LogicalTreeHelper.GetParent(cur);
        }
        return null;
    }

    public static Block? FindTopLevelBlock(DependencyObject? start)
    {
        Block? lastBlock = null;
        var cur = start;
        while (cur is not null)
        {
            if (cur is Block b)
            {
                lastBlock = b;
                if (b.Parent is FlowDocument)
                    return b;
            }
            cur = LogicalTreeHelper.GetParent(cur);
        }
        return lastBlock;
    }

    private static bool IsInlineCodeAt(TextSelection sel)
    {
        object ffVal = sel.GetPropertyValue(TextElement.FontFamilyProperty);
        if (ffVal is FontFamily ff)
        {
            return ff.Source.Contains("Cascadia", StringComparison.OrdinalIgnoreCase) ||
                   ff.Source.Contains("Consolas", StringComparison.OrdinalIgnoreCase);
        }

        if (!sel.IsEmpty)
            return false;

        var cur = sel.Start.Parent;
        while (cur is not null && cur is not Block)
        {
            if (OmniSemantic.GetIsInlineCode(cur)) return true;
            cur = LogicalTreeHelper.GetParent(cur);
        }
        return false;
    }

    private static SemanticColor? GetHighlightAt(TextSelection sel)
    {
        object bgVal = sel.GetPropertyValue(TextElement.BackgroundProperty);
        if (bgVal is null)
            return null;

        if (bgVal is SolidColorBrush scb)
        {
            var matched = FlowDocumentMapper.MatchHighlightBrushToSemanticColor(scb.Color);
            if (matched.HasValue)
                return matched;
        }

        var cur = sel.Start.Parent;
        while (cur is not null && cur is not Block)
        {
            var hl = OmniSemantic.GetHighlightColor(cur);
            if (hl.HasValue) return hl;
            cur = LogicalTreeHelper.GetParent(cur);
        }

        return null;
    }

    private static SemanticColor? GetTextColorAt(TextSelection sel)
    {
        object fgVal = sel.GetPropertyValue(TextElement.ForegroundProperty);
        if (fgVal is SolidColorBrush scb)
            return FlowDocumentMapper.MatchTextBrushToSemanticColor(scb.Color);

        var cur = sel.Start.Parent;
        while (cur is not null && cur is not Block)
        {
            var fg = OmniSemantic.GetTextColor(cur);
            if (fg.HasValue) return fg;
            cur = LogicalTreeHelper.GetParent(cur);
        }

        return null;
    }

    private static List<Run> EnumerateSelectedRuns(TextSelection sel)
    {
        var runs = new List<Run>();
        if (sel.IsEmpty)
            return runs;

        TextPointer? pos = sel.Start;
        while (pos is not null && pos.CompareTo(sel.End) < 0)
        {
            if (pos.Parent is Run run &&
                !runs.Contains(run) &&
                run.ContentStart.CompareTo(sel.Start) >= 0 &&
                run.ContentEnd.CompareTo(sel.End) <= 0)
            {
                runs.Add(run);
            }
            pos = pos.GetNextContextPosition(LogicalDirection.Forward);
        }
        return runs;
    }
}
