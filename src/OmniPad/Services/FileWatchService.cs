using System.Collections.Concurrent;
using System.IO;

namespace OmniPad.Services;

/// <summary>
/// Watches open files for external edits (e.g. from AI coding agents or external editors)
/// with 250 ms debounce and self-save suppression.
/// </summary>
public sealed class FileWatchService : IDisposable
{
    public event Action<string>? ExternalFileChanged;

    private readonly Dictionary<string, FileSystemWatcher> _watchers = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, DateTime> _suppressedUntil = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _debounceTokens = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _lock = new();

    public void WatchFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath)) return;
        string fullPath = Path.GetFullPath(filePath);
        string? dir = Path.GetDirectoryName(fullPath);
        string fileName = Path.GetFileName(fullPath);
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;

        lock (_lock)
        {
            if (_watchers.ContainsKey(fullPath))
                return;

            var fsw = new FileSystemWatcher(dir, fileName)
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName | NotifyFilters.CreationTime,
                EnableRaisingEvents = true
            };

            fsw.Changed += (_, _) => ScheduleNotification(fullPath);
            fsw.Created += (_, _) => ScheduleNotification(fullPath);
            fsw.Renamed += (_, e) =>
            {
                if (string.Equals(Path.GetFullPath(e.FullPath), fullPath, StringComparison.OrdinalIgnoreCase))
                    ScheduleNotification(fullPath);
            };

            _watchers[fullPath] = fsw;
        }
    }

    public void UnwatchFile(string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath)) return;
        string fullPath = Path.GetFullPath(filePath);

        lock (_lock)
        {
            if (_watchers.Remove(fullPath, out var fsw))
            {
                fsw.EnableRaisingEvents = false;
                fsw.Dispose();
            }
        }
    }

    public void SuppressBriefly(string filePath, int milliseconds = 900)
    {
        if (string.IsNullOrWhiteSpace(filePath)) return;
        _suppressedUntil[Path.GetFullPath(filePath)] = DateTime.UtcNow.AddMilliseconds(milliseconds);
    }

    private void ScheduleNotification(string fullPath)
    {
        if (_suppressedUntil.TryGetValue(fullPath, out var until) && DateTime.UtcNow < until)
            return;

        if (_debounceTokens.TryGetValue(fullPath, out var existing))
        {
            existing.Cancel();
            existing.Dispose();
        }

        var cts = new CancellationTokenSource();
        _debounceTokens[fullPath] = cts;

        _ = Task.Delay(250, cts.Token).ContinueWith(t =>
        {
            if (t.IsCanceled) return;
            if (_suppressedUntil.TryGetValue(fullPath, out var supUntil) && DateTime.UtcNow < supUntil)
                return;
            if (File.Exists(fullPath))
                ExternalFileChanged?.Invoke(fullPath);
        }, TaskScheduler.Default);
    }

    public void Dispose()
    {
        lock (_lock)
        {
            foreach (var fsw in _watchers.Values)
            {
                fsw.EnableRaisingEvents = false;
                fsw.Dispose();
            }
            _watchers.Clear();
        }
        foreach (var cts in _debounceTokens.Values)
        {
            cts.Cancel();
            cts.Dispose();
        }
        _debounceTokens.Clear();
    }
}
