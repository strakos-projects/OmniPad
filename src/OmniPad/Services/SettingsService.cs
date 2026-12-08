using System.IO;
using System.Text.Json;
using OmniPad.Core.Model;

namespace OmniPad.Services;

public enum FontScalePreset
{
    Compact,
    Standard,
    Large
}

public sealed class SavedTabEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string? FilePath { get; set; }
    public string Title { get; set; } = "Nová poznámka";
    public bool IsPinned { get; set; }
}

public sealed class AppSettings
{
    public bool IsDarkTheme { get; set; } = true;
    public FontScalePreset FontScale { get; set; } = FontScalePreset.Standard;
    public bool WideMode { get; set; } = false;
    public bool ShowOutline { get; set; } = false;
    public bool AutoFormatOnType { get; set; } = true;
    public bool AutoReloadExternalChanges { get; set; } = true;
    public SemanticColor LastHighlightColor { get; set; } = SemanticColor.Yellow;
    public double WindowWidth { get; set; } = 1120;
    public double WindowHeight { get; set; } = 740;
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public bool WindowMaximized { get; set; } = false;
    public List<string> RecentFiles { get; set; } = [];
    public List<SavedTabEntry> OpenTabs { get; set; } = [];
    public int ActiveTabIndex { get; set; } = 0;

    public double ResolveBaseFontSize() => FontScale switch
    {
        FontScalePreset.Compact => 14.0,
        FontScalePreset.Large => 17.5,
        _ => 15.5
    };
}

public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public string DataDirectory { get; }
    public string SettingsPath { get; }
    public string DraftsDirectory { get; }

    public AppSettings Current { get; private set; } = new();

    public SettingsService(string? customDataDirectory = null)
    {
        if (!string.IsNullOrWhiteSpace(customDataDirectory))
        {
            DataDirectory = customDataDirectory;
        }
        else
        {
            string exeDir = AppContext.BaseDirectory;
            bool isPortable = File.Exists(Path.Combine(exeDir, "portable.flag"));

            DataDirectory = isPortable
                ? Path.Combine(exeDir, "OmniPadData")
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OmniPad");
        }

        Directory.CreateDirectory(DataDirectory);
        DraftsDirectory = Path.Combine(DataDirectory, "Drafts");
        Directory.CreateDirectory(DraftsDirectory);
        SettingsPath = Path.Combine(DataDirectory, "settings.json");
    }

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                string json = File.ReadAllText(SettingsPath);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (loaded is not null)
                    Current = loaded;
            }
        }
        catch
        {
            Current = new AppSettings();
        }
        return Current;
    }

    public void Save()
    {
        try
        {
            string json = JsonSerializer.Serialize(Current, JsonOptions);
            string tempPath = SettingsPath + ".tmp";
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, SettingsPath, overwrite: true);
        }
        catch
        {
            // Ignore transient IO contention on close
        }
    }

    public void AddRecentFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        string full = Path.GetFullPath(path);
        Current.RecentFiles.RemoveAll(p => string.Equals(p, full, StringComparison.OrdinalIgnoreCase));
        Current.RecentFiles.Insert(0, full);
        if (Current.RecentFiles.Count > 20)
            Current.RecentFiles.RemoveRange(20, Current.RecentFiles.Count - 20);
    }
}
