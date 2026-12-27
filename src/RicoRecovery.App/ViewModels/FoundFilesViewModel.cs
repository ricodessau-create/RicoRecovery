using System.Windows.Data;
using System.IO;
using System.Collections.ObjectModel;
using System.Text.Json;
using System.Windows.Input;
using RicoRecovery.App.Mvvm;
using RicoRecovery.App.Services;
using RicoRecovery.Core.Evaluation;
using RicoRecovery.Core.Formatting;
using RicoRecovery.Core.Models;

namespace RicoRecovery.App.ViewModels;

public sealed class FoundFilesViewModel : PageViewModel
{
    private readonly AppServices services;
    private readonly AppState state;
    private string filter = string.Empty;
    private int loadVersion;
    private (Guid Id, SessionStatus Status, long Files)? loaded;
    private ObservableCollection<FoundFileRowViewModel> files = [];
    private bool isLoading;
    private bool selectAll;
    private bool bulkUpdate;
    private string statusText = "Noch keine Scan-Sitzung ausgewählt.";

    public FoundFilesViewModel(AppServices services, AppState state)
        : base("Gefundene Dateien", "Alle erkannten Dateien im Überblick – mit Einschätzung der Wiederherstellungschance.")
    {
        this.services = services;
        this.state = state;
        RefreshCommand = new RelayCommand(() => _ = LoadAsync(true));
        SelectAllCommand = new RelayCommand(() => SetAllSelected(true), () => Files.Count > 0);
        ClearSelectionCommand = new RelayCommand(() => SetAllSelected(false), () => SelectedCount > 0);
        PreviewCommand = new RelayCommand(OpenPreview, CanOpenPreview);
        RecoveryCommand = new RelayCommand(OpenRecovery, CanOpenRecovery);
        state.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(AppState.Source) or nameof(AppState.ResultsSourceKey))
            {
                RaiseCommandStates();
            }
        };
    }

    public ObservableCollection<FoundFileRowViewModel> Files
    {
        get => files;
        private set => SetProperty(ref files, value);
    }

    public ICommand RefreshCommand { get; }

    public ICommand SelectAllCommand { get; }

    public ICommand ClearSelectionCommand { get; }

    public ICommand PreviewCommand { get; }

    public ICommand RecoveryCommand { get; }

    public bool IsLoading
    {
        get => isLoading;
        private set => SetProperty(ref isLoading, value);
    }

    public string StatusText
    {
        get => statusText;
        private set => SetProperty(ref statusText, value);
    }

    public string Filter
    {
        get => filter;
        set
        {
            if (SetProperty(ref filter, value))
            {
                ApplyFilter();
            }
        }
    }

    public bool SelectAll
    {
        get => selectAll;
        set
        {
            if (SetProperty(ref selectAll, value))
            {
                SetAllSelected(value);
            }
        }
    }

    public int TotalCount => Files.Count;

    public int VisibleCount => Files.Count(Matches);

    public int SelectedCount => Files.Count(item => item.IsSelected);

    public string SelectedText => $"{SelectedCount:N0} ausgewählt";

    public override void OnNavigatedTo() => _ = LoadAsync();

    private bool HasMatchingSource => state.Source is not null && state.Source.Key == state.ResultsSourceKey;

    private bool CanOpenPreview() => HasMatchingSource && Files.Any(item => item.IsSelected && item.Entry is not null);

    private bool CanOpenRecovery() => HasMatchingSource && Files.Any(item => item.IsSelected);

    private async Task LoadAsync(bool force = false)
    {
        var version = ++loadVersion;
        ScanSession? session = null;

        try
        {
            session = state.LastSessionId is { } current ? services.Sessions.Load(current) : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            StatusText = "Ergebnisse konnten nicht gelesen werden: " + exception.Message;
            return;
        }

        if (!force && session is not null && loaded == (session.Id, session.Status, session.FilesFound))
        {
            IsLoading = false;
            RaiseCommandStates();
            return;
        }

        loaded = null;
        state.SelectedEntry = null;
        state.SelectedEntries = Array.Empty<FileSystemEntry>();
        state.SelectedCarvedFiles = Array.Empty<StoredCarvedFile>();
        Show([]);

        if (session is null)
        {
            StatusText = state.LastSessionId is null ? "Es gibt noch keine Scan-Ergebnisse." : "Die Scan-Sitzung wurde nicht gefunden.";
            state.ResultsSourceKey = null;
            IsLoading = false;
            return;
        }

        IsLoading = true;
        StatusText = "Ergebnisse werden geladen …";

        try
        {
            var id = session.Id;
            var rows = await Task.Run(() => ReadRowsAsync(id));

            if (version != loadVersion)
            {
                return;
            }

            state.ResultsSourceKey = session.SourceKey;

            foreach (var row in rows)
            {
                Attach(row);
            }

            Show(rows);
            loaded = (session.Id, session.Status, session.FilesFound);

            StatusText = HasMatchingSource
                ? $"{session.SourceName}  ·  {session.Created:dd.MM.yyyy HH:mm}  ·  {rows.Count:N0} Funde. Die Einschätzung ist eine technische Prognose, keine Erfolgsgarantie."
                : $"{session.SourceName}  ·  {rows.Count:N0} Funde geladen. Wähle die ursprüngliche Scanquelle erneut aus, bevor du Vorschau oder Wiederherstellung verwendest.";
        }
        catch (Exception exception)
        {
            if (version == loadVersion)
            {
                StatusText = "Ergebnisse konnten nicht gelesen werden: " + exception.Message;
            }
        }
        finally
        {
            if (version == loadVersion)
            {
                IsLoading = false;
            }
        }
    }

    private async Task<List<FoundFileRowViewModel>> ReadRowsAsync(Guid id)
    {
        var rows = new List<FoundFileRowViewModel>();

        await foreach (var item in services.Sessions.ReadItemsAsync(id))
        {
            rows.Add(new FoundFileRowViewModel(item.Entry, RecoverabilityEvaluator.Evaluate(item.Entry)));
        }

        await foreach (var carved in services.Sessions.ReadCarvedAsync(id))
        {
            rows.Add(FoundFileRowViewModel.FromCarved(carved));
        }

        return rows;
    }

    private void Attach(FoundFileRowViewModel row)
    {
        row.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(FoundFileRowViewModel.IsSelected) && !bulkUpdate)
            {
                NotifyCounts();
            }
        };
    }

    private void Show(List<FoundFileRowViewModel> rows)
    {
        Files = new ObservableCollection<FoundFileRowViewModel>(rows);
        CollectionViewSource.GetDefaultView(Files).Filter = item => Matches((FoundFileRowViewModel)item);
        selectAll = false;
        OnPropertyChanged(nameof(SelectAll));
        NotifyCounts();
    }

    private bool Matches(FoundFileRowViewModel file) =>
        string.IsNullOrWhiteSpace(filter)
        || file.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)
        || file.Path.Contains(filter, StringComparison.OrdinalIgnoreCase)
        || file.FileSystem.Contains(filter, StringComparison.OrdinalIgnoreCase)
        || file.TypeText.Contains(filter, StringComparison.OrdinalIgnoreCase);

    private void OpenRecovery()
    {
        if (!HasMatchingSource)
        {
            StatusText = "Wähle zuerst die ursprüngliche Scanquelle erneut aus.";

            return;
        }

        state.SelectedEntries = Files.Where(item => item.IsSelected && item.Entry is not null).Select(item => item.Entry!).ToList();
        state.SelectedCarvedFiles = Files.Where(item => item.IsSelected && item.Carved is not null).Select(item => item.Carved!).ToList();
        state.Navigate(PageId.Recovery);
    }

    private void OpenPreview()
    {
        if (!HasMatchingSource)
        {
            StatusText = "Wähle zuerst die ursprüngliche Scanquelle erneut aus.";

            return;
        }

        var selected = Files.FirstOrDefault(item => item.IsSelected && item.Entry is not null);

        if (selected?.Entry is null)
        {
            StatusText = "Die Vorschau ist nur für Dateien aus dem Dateisystem verfügbar, nicht für Signaturfunde.";

            return;
        }

        state.SelectedEntry = selected.Entry;
        state.Navigate(PageId.Preview);
    }

    private void SetAllSelected(bool value)
    {
        bulkUpdate = true;

        try
        {
            foreach (var file in Files.Where(item => item.IsSelectable && Matches(item)).ToList())
            {
                file.IsSelected = value;
            }
        }
        finally
        {
            bulkUpdate = false;
        }

        NotifyCounts();
    }

    private void ApplyFilter()
    {
        CollectionViewSource.GetDefaultView(Files).Refresh();
        NotifyCounts();
    }

    private void RaiseCommandStates()
    {
        ((RelayCommand)SelectAllCommand).RaiseCanExecuteChanged();
        ((RelayCommand)ClearSelectionCommand).RaiseCanExecuteChanged();
        ((RelayCommand)PreviewCommand).RaiseCanExecuteChanged();
        ((RelayCommand)RecoveryCommand).RaiseCanExecuteChanged();
    }

    private void NotifyCounts()
    {
        OnPropertyChanged(nameof(TotalCount));
        OnPropertyChanged(nameof(VisibleCount));
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(SelectedText));
        RaiseCommandStates();
    }
}

public sealed class FoundFileRowViewModel : ObservableObject
{
    private bool isSelected;

    public FoundFileRowViewModel(FileSystemEntry entry, RecoverabilityAssessment assessment)
    {
        Entry = entry;
        Assessment = assessment;
        Name = entry.Name;
        Path = entry.Path;
        SizeBytes = entry.Size;
        SizeText = SizeFormatter.Format(entry.Size);
        TypeText = entry.IsDirectory ? "Ordner" : System.IO.Path.GetExtension(entry.Name).TrimStart('.').ToUpperInvariant();
        StateText = entry.IsDeleted ? "Gelöscht" : "Vorhanden";
        FileSystem = entry.FileSystem.ToString();
        Condition = assessment.Title;
        ConditionDetail = string.Join(" ", assessment.Reasons);
        IsSelectable = !entry.IsDirectory && assessment.Status != RecoverabilityStatus.NotReconstructable;
    }

    private FoundFileRowViewModel(StoredCarvedFile carved)
    {
        Carved = carved;
        Assessment = AssessCarved(carved);
        Name = $"{carved.SignatureName}_{carved.Offset:X}.{carved.Extension.TrimStart('.')}";
        Path = $"Tiefenscan · Offset 0x{carved.Offset:X}";
        SizeBytes = carved.Length;
        SizeText = SizeFormatter.Format(carved.Length);
        TypeText = System.IO.Path.GetExtension(Name).TrimStart('.').ToUpperInvariant();
        StateText = "Signaturfund";
        FileSystem = "Tiefenscan";
        Condition = Assessment.Title;
        ConditionDetail = string.Join(" ", Assessment.Reasons);
        IsSelectable = carved.Length > 0;
    }

    public FileSystemEntry? Entry { get; }

    public StoredCarvedFile? Carved { get; }

    public RecoverabilityAssessment? Assessment { get; }

    public string Name { get; }

    public string Path { get; }

    public long SizeBytes { get; }

    public string SizeText { get; }

    public string TypeText { get; }

    public string StateText { get; }

    public string FileSystem { get; }

    public string Condition { get; }

    public string ConditionDetail { get; }

    public bool IsSelectable { get; }

    public bool IsSelected
    {
        get => isSelected;
        set
        {
            if (IsSelectable)
            {
                SetProperty(ref isSelected, value);
            }
        }
    }

    public static FoundFileRowViewModel FromCarved(StoredCarvedFile carved) => new(carved);

    private static RecoverabilityAssessment AssessCarved(StoredCarvedFile carved)
    {
        var status = carved.Integrity switch
        {
            IntegrityStatus.Valid => RecoverabilityStatus.VeryGood,
            IntegrityStatus.Plausible => RecoverabilityStatus.Limited,
            IntegrityStatus.Truncated or IntegrityStatus.Damaged => RecoverabilityStatus.PartiallyDamaged,
            _ => RecoverabilityStatus.Uncertain
        };

        return new RecoverabilityAssessment(status, [$"Signaturfund mit Integritätsstatus {carved.Integrity}."]);
    }
}
