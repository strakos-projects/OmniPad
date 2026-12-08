using System.Windows;
using System.Windows.Media;
using OmniPad.Interop;

namespace OmniPad.Services;

public static class ThemeService
{
    public static bool IsDark { get; private set; } = true;

    public static void ApplyTheme(bool isDark)
    {
        IsDark = isDark;
        var app = Application.Current;
        if (app is null) return;

        string themeUri = isDark ? "Themes/Dark.xaml" : "Themes/Light.xaml";
        var newTheme = new ResourceDictionary { Source = new Uri(themeUri, UriKind.Relative) };

        var merged = app.Resources.MergedDictionaries;
        ResourceDictionary? existingTheme = merged.FirstOrDefault(d =>
            d.Source is not null &&
            (d.Source.OriginalString.EndsWith("Dark.xaml", StringComparison.OrdinalIgnoreCase) ||
             d.Source.OriginalString.EndsWith("Light.xaml", StringComparison.OrdinalIgnoreCase)));

        if (existingTheme is not null)
        {
            int idx = merged.IndexOf(existingTheme);
            merged[idx] = newTheme;
        }
        else
        {
            merged.Insert(0, newTheme);
        }

        foreach (Window win in app.Windows)
            ApplyWindowChrome(win);
    }

    public static void ApplyWindowChrome(Window window)
    {
        var captionColor = GetColor("ChromeBgColor", IsDark ? Color.FromRgb(17, 19, 23) : Color.FromRgb(241, 243, 246));
        var textColor = GetColor("TextPrimaryColor", IsDark ? Color.FromRgb(236, 239, 244) : Color.FromRgb(20, 24, 31));
        var borderColor = GetColor("BorderColor", IsDark ? Color.FromRgb(42, 48, 60) : Color.FromRgb(220, 225, 233));

        DwmNative.ApplyTitleBarTheme(window, IsDark, captionColor, textColor, borderColor);
    }

    private static Color GetColor(string key, Color fallback) =>
        Application.Current?.TryFindResource(key) is Color c ? c : fallback;
}
