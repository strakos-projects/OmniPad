using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace OmniPad.Services;

/// <summary>
/// Registers .opad (and optionally .md) file associations in HKCU\Software\Classes
/// without requiring UAC / administrator privileges.
/// </summary>
public static partial class FileAssociationHelper
{
    private const string ProgId = "OmniPad.Document";
    private const uint SHCNE_ASSOCCHANGED = 0x08000000;
    private const uint SHCNF_IDLIST = 0x0000;

    [LibraryImport("shell32.dll")]
    private static partial void SHChangeNotify(uint wEventId, uint uFlags, nint dwItem1, nint dwItem2);

    public static bool IsExtensionAssociated(string extension)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey($@"Software\Classes\{extension}");
            string? val = key?.GetValue(null) as string;
            return string.Equals(val, ProgId, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public static (bool Success, string Message) RegisterExtension(string extension)
    {
        try
        {
            string? exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath))
                return (false, "Nepodařilo se zjistit cestu ke spustitelnému souboru OmniPad.");

            using (var progKey = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{ProgId}"))
            {
                progKey.SetValue(null, "OmniPad Dokument");
                using var iconKey = progKey.CreateSubKey("DefaultIcon");
                iconKey.SetValue(null, $"\"{exePath}\",0");

                using var cmdKey = progKey.CreateSubKey(@"shell\open\command");
                cmdKey.SetValue(null, $"\"{exePath}\" \"%1\"");
            }

            using (var extKey = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{extension}"))
            {
                extKey.SetValue(null, ProgId);
                extKey.SetValue("PerceivedType", "text");
                extKey.SetValue("Content Type", "text/markdown");

                using var openWith = extKey.CreateSubKey("OpenWithProgids");
                openWith.SetValue(ProgId, "");
            }

            SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, nint.Zero, nint.Zero);
            return (true, $"Přípona {extension} byla úspěšně přiřazena aplikaci OmniPad.");
        }
        catch (Exception ex)
        {
            return (false, $"Nepodařilo se registrovat příponu {extension}: {ex.Message}");
        }
    }

    public static (bool Success, string Message) UnregisterExtension(string extension)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey($@"Software\Classes\{extension}", writable: true);
            if (key is not null && string.Equals(key.GetValue(null) as string, ProgId, StringComparison.OrdinalIgnoreCase))
            {
                key.DeleteValue("", throwOnMissingValue: false);
            }
            SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, nint.Zero, nint.Zero);
            return (true, $"Asociace pro {extension} byla odebrána.");
        }
        catch (Exception ex)
        {
            return (false, $"Chyba při odebírání asociace {extension}: {ex.Message}");
        }
    }
}
