using System.Windows;
using OmniPad.Core.Ai;
using OmniPad.Interop;
using OmniPad.Services;

namespace OmniPad.Views;

public partial class AiPromptDialog : Window
{
    private readonly Func<string> _getCurrentOpadSource;
    private readonly Action _onInsertDemoRequested;

    public AiPromptDialog(Func<string> getCurrentOpadSource, Action onInsertDemoRequested)
    {
        InitializeComponent();
        _getCurrentOpadSource = getCurrentOpadSource;
        _onInsertDemoRequested = onInsertDemoRequested;
        PromptPreviewBox.Text = AiPromptTemplates.FormatInstructionPrompt;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ThemeService.ApplyWindowChrome(this);
    }

    private void OnCopyInstructions(object sender, RoutedEventArgs e)
    {
        ClipboardHelper.SetPlainText(AiPromptTemplates.FormatInstructionPrompt);
        FeedbackLabel.Text = "✓ Instrukce pro AI zkopírovány do schránky.";
    }

    private void OnCopyWithDocument(object sender, RoutedEventArgs e)
    {
        string prompt = AiPromptTemplates.BuildEditDocumentPrompt(_getCurrentOpadSource());
        ClipboardHelper.SetPlainText(prompt);
        FeedbackLabel.Text = "✓ Instrukce včetně aktuálního dokumentu zkopírovány do schránky.";
    }

    private void OnInsertDemo(object sender, RoutedEventArgs e)
    {
        _onInsertDemoRequested();
        Close();
    }
}
