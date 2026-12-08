using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Documents;
using OmniPad.Core.Model;

namespace OmniPad.Services;

public sealed class DocumentSession : INotifyPropertyChanged
{
    private string _title = "Nová poznámka";
    private string? _filePath;
    private bool _isPinned;
    private bool _isDirty;
    private bool _isActive;
    private bool _hasExternalConflict;
    private string _saveStatusLabel = "Připraveno";

    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public FlowDocument Document { get; set; } = new();
    public DocumentMetadata Metadata { get; set; } = new();
    public string LastSavedHash { get; set; } = "";
    public double ScrollOffset { get; set; }

    public string Title
    {
        get => _title;
        set { if (_title != value) { _title = value; OnPropertyChanged(); OnPropertyChanged(nameof(DisplayTitle)); } }
    }

    public string? FilePath
    {
        get => _filePath;
        set
        {
            if (_filePath != value)
            {
                _filePath = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(FileName));
                OnPropertyChanged(nameof(FileExtensionLabel));
                OnPropertyChanged(nameof(TooltipText));
            }
        }
    }

    public bool IsPinned
    {
        get => _isPinned;
        set { if (_isPinned != value) { _isPinned = value; OnPropertyChanged(); } }
    }

    public bool IsDirty
    {
        get => _isDirty;
        set { if (_isDirty != value) { _isDirty = value; OnPropertyChanged(); } }
    }

    public bool IsActive
    {
        get => _isActive;
        set { if (_isActive != value) { _isActive = value; OnPropertyChanged(); } }
    }

    public bool HasExternalConflict
    {
        get => _hasExternalConflict;
        set { if (_hasExternalConflict != value) { _hasExternalConflict = value; OnPropertyChanged(); } }
    }

    public string SaveStatusLabel
    {
        get => _saveStatusLabel;
        set { if (_saveStatusLabel != value) { _saveStatusLabel = value; OnPropertyChanged(); } }
    }

    public string DisplayTitle => Title.Length > 26 ? Title[..25] + "…" : Title;
    public string FileName => string.IsNullOrWhiteSpace(FilePath) ? Title : Path.GetFileName(FilePath);
    public string FileExtensionLabel => string.IsNullOrWhiteSpace(FilePath) ? ".opad (koncept)" : Path.GetExtension(FilePath).ToLowerInvariant();
    public string TooltipText => string.IsNullOrWhiteSpace(FilePath) ? $"{Title} (automaticky zálohovaný koncept)" : FilePath;

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
