using System.Windows;
using OmniPad.Services;

namespace OmniPad.Views;

public partial class SettingsDialog : Window
{
    private readonly AppSettings _settings;

    public SettingsDialog(AppSettings settings)
    {
        InitializeComponent();
        _settings = settings;

        DarkThemeRadio.IsChecked = settings.IsDarkTheme;
        LightThemeRadio.IsChecked = !settings.IsDarkTheme;

        FontCompactRadio.IsChecked = settings.FontScale == FontScalePreset.Compact;
        FontStandardRadio.IsChecked = settings.FontScale == FontScalePreset.Standard;
        FontLargeRadio.IsChecked = settings.FontScale == FontScalePreset.Large;

        WideModeCheck.IsChecked = settings.WideMode;
        AutoFormatCheck.IsChecked = settings.AutoFormatOnType;
        AutoReloadCheck.IsChecked = settings.AutoReloadExternalChanges;

        RefreshAssociationState();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ThemeService.ApplyWindowChrome(this);
    }

    private void RefreshAssociationState()
    {
        bool opadBound = FileAssociationHelper.IsExtensionAssociated(".opad");
        OpadAssocStatus.Text = opadBound ? "Aktuálně přiřazeno k OmniPad" : "Není přiřazeno";
        OpadAssocButton.Content = opadBound ? "Odebrat" : "Přiřadit .opad";

        bool mdBound = FileAssociationHelper.IsExtensionAssociated(".md");
        MdAssocStatus.Text = mdBound ? "Aktuálně přiřazeno k OmniPad" : "Není přiřazeno";
        MdAssocButton.Content = mdBound ? "Odebrat" : "Přiřadit .md";
    }

    private void OnToggleOpadAssoc(object sender, RoutedEventArgs e)
    {
        bool bound = FileAssociationHelper.IsExtensionAssociated(".opad");
        var res = bound
            ? FileAssociationHelper.UnregisterExtension(".opad")
            : FileAssociationHelper.RegisterExtension(".opad");
        AssocFeedback.Text = res.Message;
        RefreshAssociationState();
    }

    private void OnToggleMdAssoc(object sender, RoutedEventArgs e)
    {
        bool bound = FileAssociationHelper.IsExtensionAssociated(".md");
        var res = bound
            ? FileAssociationHelper.UnregisterExtension(".md")
            : FileAssociationHelper.RegisterExtension(".md");
        AssocFeedback.Text = res.Message;
        RefreshAssociationState();
    }

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        _settings.IsDarkTheme = DarkThemeRadio.IsChecked == true;
        _settings.FontScale = FontCompactRadio.IsChecked == true ? FontScalePreset.Compact
                            : FontLargeRadio.IsChecked == true ? FontScalePreset.Large
                            : FontScalePreset.Standard;
        _settings.WideMode = WideModeCheck.IsChecked == true;
        _settings.AutoFormatOnType = AutoFormatCheck.IsChecked == true;
        _settings.AutoReloadExternalChanges = AutoReloadCheck.IsChecked == true;

        DialogResult = true;
    }
}
