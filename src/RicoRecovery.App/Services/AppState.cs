using RicoRecovery.App.Mvvm;
using RicoRecovery.Core.Models;

namespace RicoRecovery.App.Services;

public sealed class AppState : ObservableObject
{
    private ScanSource? source;
    private FileSystemEntry? selectedEntry;
    private IReadOnlyList<FileSystemEntry> selectedEntries = Array.Empty<FileSystemEntry>();
    private IReadOnlyList<StoredCarvedFile> selectedCarvedFiles = Array.Empty<StoredCarvedFile>();
    private string? resultsSourceKey;
    private Guid? lastSessionId;
    private bool isScanRunning;
    private bool isRecoveryRunning;
    private string statusText = "Bereit";
    private string progressBadge = string.Empty;

    public event Action<PageId>? NavigationRequested;

    public string? ResultsSourceKey
    {
        get => resultsSourceKey;
        set => SetProperty(ref resultsSourceKey, value);
    }

    public IReadOnlyList<StoredCarvedFile> SelectedCarvedFiles
    {
        get => selectedCarvedFiles;
        set => SetProperty(ref selectedCarvedFiles, value);
    }

    public IReadOnlyList<FileSystemEntry> SelectedEntries
    {
        get => selectedEntries;
        set => SetProperty(ref selectedEntries, value);
    }

    public FileSystemEntry? SelectedEntry
    {
        get => selectedEntry;
        set => SetProperty(ref selectedEntry, value);
    }

    public ScanSource? Source
    {
        get => source;
        set => SetProperty(ref source, value);
    }

    public Guid? LastSessionId
    {
        get => lastSessionId;
        set => SetProperty(ref lastSessionId, value);
    }

    public bool IsScanRunning
    {
        get => isScanRunning;
        set
        {
            if (SetProperty(ref isScanRunning, value))
            {
                OnPropertyChanged(nameof(IsBusy));
            }
        }
    }

    public bool IsRecoveryRunning
    {
        get => isRecoveryRunning;
        set
        {
            if (SetProperty(ref isRecoveryRunning, value))
            {
                OnPropertyChanged(nameof(IsBusy));
            }
        }
    }

    public bool IsBusy => isScanRunning || isRecoveryRunning;

    public string StatusText
    {
        get => statusText;
        set => SetProperty(ref statusText, value);
    }

    public string ProgressBadge
    {
        get => progressBadge;
        set => SetProperty(ref progressBadge, value);
    }

    public ScanMethod PreferredMethod { get; set; } = ScanMethod.QuickScan;

    public ScanRequest? PendingScan { get; set; }

    public Guid? PendingResume { get; set; }

    public void Navigate(PageId page) => NavigationRequested?.Invoke(page);
}
