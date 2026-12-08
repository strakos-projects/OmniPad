using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using OmniPad.Core.Export;
using OmniPad.Core.Model;
using OmniPad.Core.Serialization;
using OmniPad.Interop;

namespace OmniPad.Editor;

public sealed class OmniRichTextBox : RichTextBox
{
    public event Action<SmartPasteResult>? SmartPastePerformed;
    public event Action<double>? ZoomChanged;
    public event Action? DocumentMutated;

    public bool AutoFormatOnType { get; set; } = true;
    public double BaseFontSize { get; set; } = 15.5;
    public double ZoomFactor { get; private set; } = 1.0;

    public FormattingController? Formatting { get; set; }
    public SmartPasteService? SmartPaste { get; set; }
    public Action<string>? LinkActivated { get; set; }

    public OmniRichTextBox()
    {
        IsDocumentEnabled = true;
        AcceptsTab = true;
        AcceptsReturn = true;
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        BorderThickness = new Thickness(0);
        Background = System.Windows.Media.Brushes.Transparent;
        AutoWordSelection = false;

        DataObject.AddPastingHandler(this, OnPasting);
        DataObject.AddCopyingHandler(this, OnCopying);
    }

    public void SetZoom(double factor)
    {
        ZoomFactor = Math.Clamp(Math.Round(factor, 2), 0.70, 2.20);
        ZoomChanged?.Invoke(ZoomFactor);
    }

    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            double step = e.Delta > 0 ? 0.10 : -0.10;
            SetZoom(ZoomFactor + step);
            e.Handled = true;
            return;
        }
        base.OnPreviewMouseWheel(e);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (IsReadOnly)
        {
            base.OnPreviewKeyDown(e);
            return;
        }

        var mods = Keyboard.Modifiers;

        // Ctrl+Shift+V -> Always paste plain text
        if (e.Key == Key.V && mods == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            if (SmartPaste is not null)
            {
                var res = SmartPaste.ExecuteSmartPaste(forcePlainText: true);
                SmartPastePerformed?.Invoke(res);
                e.Handled = true;
                return;
            }
        }

        // Ctrl+Enter -> Toggle checkbox on TaskItem OR escape from CodeBlock/Callout/Quote
        if (e.Key == Key.Enter && mods == ModifierKeys.Control)
        {
            var para = CaretPosition.Paragraph;
            if (para is not null)
            {
                if (OmniSemantic.GetBlockKind(para) == OmniBlockKind.TaskItem)
                {
                    Formatting?.ToggleCurrentTaskCheckedState();
                    e.Handled = true;
                    return;
                }

                var sec = FormattingController.FindAncestorSection(para);
                if (sec is not null)
                {
                    EscapeSectionToNormalParagraph(sec);
                    e.Handled = true;
                    return;
                }
            }
        }

        // Enter key handling
        if (e.Key == Key.Enter && mods == ModifierKeys.None)
        {
            if (HandleEnterKey())
            {
                e.Handled = true;
                return;
            }
        }

        // Space key -> instant Markdown-style block auto-format at start of line
        if (e.Key == Key.Space && mods == ModifierKeys.None && AutoFormatOnType)
        {
            if (TryAutoFormatOnSpace())
            {
                e.Handled = true;
                return;
            }
        }

        // Backspace at start of Heading / TaskItem / Divider -> clean downgrade to Normal
        if (e.Key == Key.Back && mods == ModifierKeys.None)
        {
            if (HandleBackspaceAtBlockStart())
            {
                e.Handled = true;
                return;
            }
        }

        // Tab inside CodeBlock inserts 2 spaces
        if (e.Key == Key.Tab && mods == ModifierKeys.None)
        {
            var para = CaretPosition.Paragraph;
            if (FormattingController.FindAncestorSection(para, OmniBlockKind.CodeBlock) is not null)
            {
                using (DeclareChangeBlock())
                {
                    Selection.Text = "  ";
                    CaretPosition = Selection.End;
                }
                e.Handled = true;
                return;
            }
        }

        base.OnPreviewKeyDown(e);
    }

    private bool HandleEnterKey()
    {
        var para = CaretPosition.Paragraph;
        if (para is null) return false;

        string lineText = new TextRange(para.ContentStart, para.ContentEnd).Text;
        var kind = OmniSemantic.GetBlockKind(para);

        // Auto-format triggers on Enter: "---" -> Divider, "```lang" -> CodeBlock
        if (AutoFormatOnType && kind == OmniBlockKind.Normal && FormattingController.FindAncestorSection(para) is null)
        {
            string trimmed = lineText.Trim();
            if (trimmed is "---" or "***" or "___")
            {
                using (DeclareChangeBlock())
                {
                    para.Inlines.Clear();
                    FlowDocumentMapper.ApplyParagraphStyle(para, OmniBlockKind.Divider, BaseFontSize);
                    var next = FlowDocumentMapper.CreateStyledParagraph(OmniBlockKind.Normal, BaseFontSize);
                    Document.Blocks.InsertAfter(para, next);
                    CaretPosition = next.ContentStart;
                }
                DocumentMutated?.Invoke();
                return true;
            }

            if (trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                string lang = trimmed[3..].Trim();
                using (DeclareChangeBlock())
                {
                    var codeSec = FlowDocumentMapper.CreateCodeSection("", lang, BaseFontSize);
                    Document.Blocks.InsertAfter(para, codeSec);
                    if (codeSec.NextBlock is null)
                        Document.Blocks.InsertAfter(codeSec, FlowDocumentMapper.CreateStyledParagraph(OmniBlockKind.Normal, BaseFontSize));
                    Document.Blocks.Remove(para);
                    if (codeSec.Blocks.FirstBlock is Paragraph firstLine)
                        CaretPosition = firstLine.ContentStart;
                }
                DocumentMutated?.Invoke();
                return true;
            }
        }

        // Heading + Enter -> always create Normal paragraph below instead of continuing Heading
        if (kind is OmniBlockKind.H1 or OmniBlockKind.H2 or OmniBlockKind.H3 or OmniBlockKind.H4)
        {
            bool atEnd = string.IsNullOrEmpty(new TextRange(CaretPosition, para.ContentEnd).Text);
            if (atEnd)
            {
                using (DeclareChangeBlock())
                {
                    var next = FlowDocumentMapper.CreateStyledParagraph(OmniBlockKind.Normal, BaseFontSize);
                    if (para.Parent is FlowDocument fd)
                        fd.Blocks.InsertAfter(para, next);
                    else if (para.Parent is Section sec)
                        sec.Blocks.InsertAfter(para, next);
                    CaretPosition = next.ContentStart;
                }
                DocumentMutated?.Invoke();
                return true;
            }
        }

        // TaskItem + Enter -> continue task list, or exit to Normal if empty
        if (kind == OmniBlockKind.TaskItem)
        {
            if (string.IsNullOrWhiteSpace(lineText))
            {
                using (DeclareChangeBlock())
                {
                    FormattingController.RemoveTaskCheckBoxFromParagraph(para);
                    FlowDocumentMapper.ApplyParagraphStyle(para, OmniBlockKind.Normal, BaseFontSize);
                    CaretPosition = para.ContentStart;
                }
                DocumentMutated?.Invoke();
                return true;
            }

            using (DeclareChangeBlock())
            {
                string tail = new TextRange(CaretPosition, para.ContentEnd).Text;
                if (!string.IsNullOrEmpty(tail))
                    new TextRange(CaretPosition, para.ContentEnd).Text = "";

                var nextTask = FlowDocumentMapper.CreateTaskParagraph(
                    false,
                    string.IsNullOrEmpty(tail) ? [] : [new TextRun(tail)],
                    BaseFontSize,
                    () => DocumentMutated?.Invoke(),
                    LinkActivated);

                if (para.Parent is FlowDocument fd)
                    fd.Blocks.InsertAfter(para, nextTask);
                else if (para.Parent is Section sec)
                    sec.Blocks.InsertAfter(para, nextTask);

                CaretPosition = nextTask.ContentEnd;
            }
            DocumentMutated?.Invoke();
            return true;
        }

        // Inside CodeBlock / Callout / Quote: Enter on empty last line escapes Section!
        var parentSec = FormattingController.FindAncestorSection(para);
        if (parentSec is not null && para == parentSec.Blocks.LastBlock && string.IsNullOrWhiteSpace(lineText) &&
            parentSec.Blocks.Count > 1 && !OmniSemantic.GetIsCalloutHeader(para))
        {
            using (DeclareChangeBlock())
            {
                parentSec.Blocks.Remove(para);
                EscapeSectionToNormalParagraph(parentSec);
            }
            return true;
        }

        return false;
    }

    private bool TryAutoFormatOnSpace()
    {
        if (!Selection.IsEmpty) return false;
        var para = CaretPosition.Paragraph;
        if (para is null) return false;

        if (OmniSemantic.GetBlockKind(para) != OmniBlockKind.Normal) return false;
        if (FormattingController.FindAncestorSection(para) is not null) return false;
        if (FormattingController.FindAncestorList(para) is not null) return false;

        string beforeCaret = new TextRange(para.ContentStart, CaretPosition).Text;

        OmniBlockKind? headingKind = beforeCaret switch
        {
            "#" => OmniBlockKind.H1,
            "##" => OmniBlockKind.H2,
            "###" => OmniBlockKind.H3,
            "####" => OmniBlockKind.H4,
            _ => null
        };

        if (headingKind.HasValue)
        {
            using (DeclareChangeBlock())
            {
                new TextRange(para.ContentStart, CaretPosition).Text = "";
                FlowDocumentMapper.ApplyParagraphStyle(para, headingKind.Value, BaseFontSize);
                CaretPosition = para.ContentStart;
            }
            DocumentMutated?.Invoke();
            return true;
        }

        if (beforeCaret is "-" or "*")
        {
            using (DeclareChangeBlock())
            {
                new TextRange(para.ContentStart, CaretPosition).Text = "";
                Formatting?.ToggleBulletList();
            }
            return true;
        }

        if (beforeCaret == "1.")
        {
            using (DeclareChangeBlock())
            {
                new TextRange(para.ContentStart, CaretPosition).Text = "";
                Formatting?.ToggleOrderedList();
            }
            return true;
        }

        if (beforeCaret is "[]" or "[ ]" or "[x]" or "[X]")
        {
            bool isChecked = beforeCaret is "[x]" or "[X]";
            using (DeclareChangeBlock())
            {
                new TextRange(para.ContentStart, CaretPosition).Text = "";
                FlowDocumentMapper.ApplyParagraphStyle(para, OmniBlockKind.TaskItem, BaseFontSize);
                OmniSemantic.SetTaskChecked(para, isChecked);
                var cb = FlowDocumentMapper.CreateTaskCheckBoxContainer(para, isChecked, () => DocumentMutated?.Invoke());
                if (para.Inlines.FirstInline is not null)
                    para.Inlines.InsertBefore(para.Inlines.FirstInline, cb);
                else
                    para.Inlines.Add(cb);
                FlowDocumentMapper.ApplyTaskCheckedVisuals(para, isChecked);
                CaretPosition = para.ContentEnd;
            }
            DocumentMutated?.Invoke();
            return true;
        }

        if (beforeCaret == ">")
        {
            using (DeclareChangeBlock())
            {
                new TextRange(para.ContentStart, CaretPosition).Text = "";
                Formatting?.InsertQuote();
            }
            return true;
        }

        if (beforeCaret == "!")
        {
            using (DeclareChangeBlock())
            {
                new TextRange(para.ContentStart, CaretPosition).Text = "";
                Formatting?.InsertCallout(CalloutKind.Tip);
            }
            return true;
        }

        return false;
    }

    private bool HandleBackspaceAtBlockStart()
    {
        if (!Selection.IsEmpty) return false;
        var para = CaretPosition.Paragraph;
        if (para is null) return false;

        var kind = OmniSemantic.GetBlockKind(para);
        string beforeCaret = new TextRange(para.ContentStart, CaretPosition).Text;

        // Caret right at start of Heading or right after Task checkbox
        if (beforeCaret.Length == 0 && kind is OmniBlockKind.H1 or OmniBlockKind.H2 or OmniBlockKind.H3 or OmniBlockKind.H4)
        {
            using (DeclareChangeBlock())
            {
                FlowDocumentMapper.ApplyParagraphStyle(para, OmniBlockKind.Normal, BaseFontSize);
            }
            DocumentMutated?.Invoke();
            return true;
        }

        if (beforeCaret.Length == 0 && kind == OmniBlockKind.TaskItem)
        {
            using (DeclareChangeBlock())
            {
                FormattingController.RemoveTaskCheckBoxFromParagraph(para);
                FlowDocumentMapper.ApplyParagraphStyle(para, OmniBlockKind.Normal, BaseFontSize);
            }
            DocumentMutated?.Invoke();
            return true;
        }

        return false;
    }

    private void EscapeSectionToNormalParagraph(Section sec)
    {
        var next = FlowDocumentMapper.CreateStyledParagraph(OmniBlockKind.Normal, BaseFontSize);
        if (sec.Parent is FlowDocument fd)
            fd.Blocks.InsertAfter(sec, next);
        else
            Document.Blocks.Add(next);
        CaretPosition = next.ContentStart;
        DocumentMutated?.Invoke();
    }

    private void OnPasting(object sender, DataObjectPastingEventArgs e)
    {
        if (SmartPaste is null) return;

        e.CancelCommand();
        var result = SmartPaste.ExecuteSmartPaste(forcePlainText: false);
        SmartPastePerformed?.Invoke(result);
    }

    private void OnCopying(object sender, DataObjectCopyingEventArgs e)
    {
        if (Selection.IsEmpty) return;

        try
        {
            // If entire document is selected, serialize full AST cleanly
            string plain = Selection.Text;
            var selectionDoc = ExtractSelectionAsOpadDocument();
            string opadSource = OpadSerializer.Serialize(selectionDoc).TrimEnd();
            string htmlFrag = StandaloneHtmlExporter.ExportBodyFragment(selectionDoc.Blocks);

            e.CancelCommand();
            ClipboardHelper.SetRichClipboard(opadSource, htmlFrag, plain);
        }
        catch
        {
            // Fall back to default WPF copy on unexpected range shape
        }
    }

    private OpadDocument ExtractSelectionAsOpadDocument()
    {
        // Fast check: whole document selected
        if (Selection.Start.CompareTo(Document.ContentStart) <= 0 &&
            Selection.End.CompareTo(Document.ContentEnd) >= 0)
        {
            return FlowDocumentMapper.FromFlowDocument(Document);
        }

        // Single paragraph partial selection -> extract runs by inspecting selection plain text or copying to temp FlowDocument
        var tempDoc = new FlowDocument();
        using var ms = new System.IO.MemoryStream();
        Selection.Save(ms, DataFormats.XamlPackage);
        ms.Position = 0;
        new TextRange(tempDoc.ContentStart, tempDoc.ContentEnd).Load(ms, DataFormats.XamlPackage);
        return FlowDocumentMapper.FromFlowDocument(tempDoc);
    }
}
