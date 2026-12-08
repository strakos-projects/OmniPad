using System.IO;
using System.Text;
using System.Windows;
using OmniPad.Core.Export;
using OmniPad.Core.Serialization;
using OmniPad.Services;
using OmniPad.Views;

namespace OmniPad;

public partial class App : Application
{
    private SingleInstanceService? _singleInstance;
    private MainWindow? _mainWindow;

    protected override void OnStartup(StartupEventArgs e)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex)
                WriteCrashLog(ex);
        };
        DispatcherUnhandledException += (_, args) =>
        {
            WriteCrashLog(args.Exception);
        };

        base.OnStartup(e);

        // 1. Headless CLI mode: OmniPad.exe --export-html input.opad output.html
        if (TryHandleHeadlessCli(e.Args))
        {
            Shutdown(0);
            return;
        }

        // 2. Read optional piped content if --stdin was passed
        string? stdinContent = null;
        if (e.Args.Any(a => string.Equals(a, "--stdin", StringComparison.OrdinalIgnoreCase)) && Console.IsInputRedirected)
        {
            using var reader = new StreamReader(Console.OpenStandardInput(), Encoding.UTF8);
            stdinContent = reader.ReadToEnd();
        }

        string[] fileArgs = e.Args
            .Where(a => !a.StartsWith("--", StringComparison.Ordinal))
            .Select(a =>
            {
                try { return Path.GetFullPath(a); } catch { return a; }
            })
            .ToArray();

        // 3. Single-instance routing (skip when reading stdin pipe so new content can be passed directly)
        if (stdinContent is null)
        {
            _singleInstance = new SingleInstanceService();
            if (!_singleInstance.TryAcquirePrimary())
            {
                SingleInstanceService.TryForwardArgumentsToPrimary(fileArgs);
                Shutdown(0);
                return;
            }
        }

        // 4. Load settings and apply theme BEFORE creating MainWindow (prevents white flash)
        var settingsService = new SettingsService();
        var settings = settingsService.Load();
        ThemeService.ApplyTheme(settings.IsDarkTheme);

        _mainWindow = new MainWindow(settingsService, fileArgs, stdinContent);
        MainWindow = _mainWindow;

        if (_singleInstance is not null)
        {
            _singleInstance.ArgumentsReceived += args =>
            {
                Dispatcher.Invoke(() => _mainWindow.HandleExternalActivation(args));
            };
            _singleInstance.StartListening();
        }

        _mainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _singleInstance?.Dispose();
        base.OnExit(e);
    }

    private static void WriteCrashLog(Exception ex)
    {
        try
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OmniPad");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "crash.log"), $"{DateTime.Now:O}\n{ex}\n", Encoding.UTF8);
        }
        catch { }
    }

    private static bool TryHandleHeadlessCli(string[] args)
    {
        if (args.Length >= 3 && string.Equals(args[0], "--export-html", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                string inputPath = Path.GetFullPath(args[1]);
                string outputPath = Path.GetFullPath(args[2]);
                bool dark = !args.Any(a => string.Equals(a, "--light", StringComparison.OrdinalIgnoreCase));

                string raw = File.ReadAllText(inputPath, Encoding.UTF8);
                var doc = OpadParser.Parse(raw);
                string html = StandaloneHtmlExporter.ExportDocument(doc, Path.GetFileNameWithoutExtension(inputPath), preferDarkTheme: dark);
                AutosaveService.WriteAtomicUtf8(outputPath, html);
            }
            catch
            {
                // Exit cleanly even on bad path in WinExe
            }
            return true;
        }
        return false;
    }
}
