using System.Windows.Documents;
using OmniPad.Core.Model;
using OmniPad.Core.Serialization;
using OmniPad.Interop;

namespace OmniPad.Editor;

public enum SmartPasteKind
{
    PlainText,
    InternalOpad,
    Markdown,
    Html
}

public sealed record SmartPasteResult(SmartPasteKind Kind, string RawPlainText, bool AppliedFormatting);

public sealed class SmartPasteService
{
    private readonly OmniRichTextBox _editor;
    private readonly Func<double> _getBaseFontSize;
    private readonly Action _onMutated;
    private readonly Action<string> _onLinkActivated;

    public SmartPasteService(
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

    public SmartPasteResult ExecuteSmartPaste(bool forcePlainText = false)
    {
        if (_editor.IsReadOnly)
            return new SmartPasteResult(SmartPasteKind.PlainText, "", false);

        string plainText = ClipboardHelper.TryGetUnicodeText() ?? "";

        // Inside a CodeBlock or when forced -> always paste clean plain text
        bool inCodeBlock = FormattingController.FindAncestorSection(_editor.CaretPosition.Paragraph, OmniBlockKind.CodeBlock) is not null;
        if (forcePlainText || inCodeBlock)
        {
            InsertPlainText(plainText);
            return new SmartPasteResult(SmartPasteKind.PlainText, plainText, false);
        }

        // 1. Internal lossless OmniPad fragment
        string? opadFragment = ClipboardHelper.TryGetOpadFragment();
        if (!string.IsNullOrEmpty(opadFragment))
        {
            var doc = OpadParser.Parse(opadFragment);
            InsertAstBlocks(doc.Blocks);
            return new SmartPasteResult(SmartPasteKind.InternalOpad, plainText, false);
        }

        // 2. Markdown / .opad text (e.g. Copy button in ChatGPT/Claude/Gemini or VS Code)
        if (!string.IsNullOrWhiteSpace(plainText) && MarkdownHeuristics.LooksLikeMarkdown(plainText))
        {
            var doc = OpadParser.Parse(plainText);
            if (doc.Blocks.Count > 0)
            {
                InsertAstBlocks(doc.Blocks);
                return new SmartPasteResult(SmartPasteKind.Markdown, plainText, true);
            }
        }

        // 3. Rich HTML fragment (e.g. mouse-selected text in ChatGPT/Claude/Gemini/Web)
        string? html = ClipboardHelper.TryGetHtmlUtf8();
        if (!string.IsNullOrWhiteSpace(html) && HasMeaningfulHtmlMarkup(html))
        {
            var blocks = HtmlFragmentParser.ParseFragment(html);
            if (blocks.Count > 0)
            {
                InsertAstBlocks(blocks);
                return new SmartPasteResult(SmartPasteKind.Html, plainText, true);
            }
        }

        // 4. Plain text fallback
        InsertPlainText(plainText);
        return new SmartPasteResult(SmartPasteKind.PlainText, plainText, false);
    }

    public void ReplaceLastPasteWithPlainText(string rawPlainText)
    {
        if (_editor.IsReadOnly) return;
        // Undo the single atomic change block from Smart Paste and insert plain text instead
        if (_editor.CanUndo)
            _editor.Undo();
        InsertPlainText(rawPlainText);
    }

    private void InsertPlainText(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        using (_editor.DeclareChangeBlock())
        {
            _editor.Selection.Text = text;
            _editor.CaretPosition = _editor.Selection.End;
        }
        _onMutated();
    }

    private void InsertAstBlocks(List<OpadBlock> astBlocks)
    {
        if (astBlocks.Count == 0) return;

        using (_editor.DeclareChangeBlock())
        {
            if (!_editor.Selection.IsEmpty)
                _editor.Selection.Text = "";

            // Single simple inline paragraph -> insert inline at caret position!
            if (astBlocks.Count == 1 && astBlocks[0] is ParagraphBlock singlePara &&
                _editor.CaretPosition.Paragraph is Paragraph currentPara &&
                OmniSemantic.GetBlockKind(currentPara) != OmniBlockKind.Divider)
            {
                var tempPara = new Paragraph();
                FlowDocumentMapper.AppendInlines(tempPara.Inlines, singlePara.Inlines, _getBaseFontSize(), _onLinkActivated);

                var insertPos = _editor.CaretPosition.GetInsertionPosition(LogicalDirection.Forward);
                // Split current paragraph? Better: insert runs directly at caret if in a Run or Paragraph
                InsertInlinesAtPosition(currentPara, insertPos, tempPara.Inlines.ToList());
                _onMutated();
                return;
            }

            // Multi-block or structural block paste -> insert flow blocks cleanly after current top-level block
            var flowBlocks = FlowDocumentMapper.CreateFlowBlocks(astBlocks, _getBaseFontSize(), _onMutated, _onLinkActivated);
            if (flowBlocks.Count == 0) return;

            var anchorPara = _editor.CaretPosition.Paragraph;
            var anchor = FormattingController.FindTopLevelBlock(anchorPara);
            bool replaceEmptyAnchor = anchor is Paragraph ap &&
                                      OmniSemantic.GetBlockKind(ap) == OmniBlockKind.Normal &&
                                      string.IsNullOrWhiteSpace(new TextRange(ap.ContentStart, ap.ContentEnd).Text);

            Block? lastInserted = null;
            if (anchor is not null && anchor.Parent is FlowDocument fd)
            {
                Block insertAfter = anchor;
                foreach (var b in flowBlocks)
                {
                    fd.Blocks.InsertAfter(insertAfter, b);
                    insertAfter = b;
                    lastInserted = b;
                }
                if (replaceEmptyAnchor && fd.Blocks.Count > flowBlocks.Count)
                    fd.Blocks.Remove(anchor);
            }
            else
            {
                foreach (var b in flowBlocks)
                {
                    _editor.Document.Blocks.Add(b);
                    lastInserted = b;
                }
            }

            if (lastInserted is not null)
                _editor.CaretPosition = lastInserted.ContentEnd;
        }

        _onMutated();
    }

    private void InsertInlinesAtPosition(Paragraph hostPara, TextPointer position, List<Inline> inlinesToInsert)
    {
        if (inlinesToInsert.Count == 0) return;

        // If caret is inside a Run, split that Run so we can insert styled inlines cleanly between halves
        if (position.Parent is Run currentRun)
        {
            string before = position.GetTextInRun(LogicalDirection.Backward);
            string after = position.GetTextInRun(LogicalDirection.Forward);
            currentRun.Text = before;

            Inline anchorInline = currentRun;
            foreach (var inl in inlinesToInsert)
            {
                if (inl.Parent is Paragraph p) p.Inlines.Remove(inl);
                hostPara.Inlines.InsertAfter(anchorInline, inl);
                anchorInline = inl;
            }

            if (!string.IsNullOrEmpty(after))
            {
                var tailRun = CloneRunStyle(currentRun, after);
                hostPara.Inlines.InsertAfter(anchorInline, tailRun);
            }

            _editor.CaretPosition = anchorInline.ElementEnd;
        }
        else
        {
            Inline? last = null;
            foreach (var inl in inlinesToInsert)
            {
                if (inl.Parent is Paragraph p) p.Inlines.Remove(inl);
                hostPara.Inlines.Add(inl);
                last = inl;
            }
            if (last is not null)
                _editor.CaretPosition = last.ElementEnd;
        }
    }

    private static Run CloneRunStyle(Run source, string text)
    {
        var copy = new Run(text)
        {
            FontWeight = source.FontWeight,
            FontStyle = source.FontStyle,
            FontFamily = source.FontFamily,
            FontSize = source.FontSize,
            TextDecorations = source.TextDecorations
        };
        var hl = OmniSemantic.GetHighlightColor(source);
        if (hl.HasValue)
        {
            OmniSemantic.SetHighlightColor(copy, hl);
            copy.SetResourceReference(TextElement.BackgroundProperty, FlowDocumentMapper.GetHighlightResourceKey(hl.Value));
        }
        var fg = OmniSemantic.GetTextColor(source);
        if (fg.HasValue)
        {
            OmniSemantic.SetTextColor(copy, fg);
            copy.SetResourceReference(TextElement.ForegroundProperty, FlowDocumentMapper.GetTextColorResourceKey(fg.Value));
        }
        if (OmniSemantic.GetIsInlineCode(source))
        {
            OmniSemantic.SetIsInlineCode(copy, true);
            if (!hl.HasValue)
                copy.SetResourceReference(TextElement.BackgroundProperty, "InlineCodeBgBrush");
        }
        return copy;
    }

    private static bool HasMeaningfulHtmlMarkup(string html)
    {
        string frag = HtmlFragmentParser.ExtractCfHtmlFragment(html);
        // Only treat HTML as rich paste if it actually contains structural or semantic tags
        string lower = frag.ToLowerInvariant();
        return lower.Contains("<h1") || lower.Contains("<h2") || lower.Contains("<h3") || lower.Contains("<h4") ||
               lower.Contains("<strong") || lower.Contains("<b ") || lower.Contains("<b>") ||
               lower.Contains("<em") || lower.Contains("<i ") || lower.Contains("<i>") ||
               lower.Contains("<ul") || lower.Contains("<ol") || lower.Contains("<li") ||
               lower.Contains("<pre") || lower.Contains("<code") || lower.Contains("<table") ||
               lower.Contains("<blockquote") || lower.Contains("<mark") || lower.Contains("<a ") ||
               lower.Contains("<u") || lower.Contains("<del") || lower.Contains("<s ");
    }
}
