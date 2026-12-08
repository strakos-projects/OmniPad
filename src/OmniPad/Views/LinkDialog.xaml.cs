using System.Windows;
using OmniPad.Services;

namespace OmniPad.Views;

public partial class LinkDialog : Window
{
    public string Url => UrlBox.Text.Trim();
    public string DisplayText => LabelBox.Text.Trim();

    public LinkDialog(string? initialUrl = null, string? initialLabel = null)
    {
        InitializeComponent();
        UrlBox.Text = initialUrl ?? "";
        LabelBox.Text = initialLabel ?? "";
        Loaded += (_, _) =>
        {
            UrlBox.Focus();
            UrlBox.SelectAll();
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ThemeService.ApplyWindowChrome(this);
    }

    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(UrlBox.Text))
        {
            UrlBox.Focus();
            return;
        }
        DialogResult = true;
    }
}
