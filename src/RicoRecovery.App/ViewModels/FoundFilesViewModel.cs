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
    private bool isLoading;
    private bool selectAll;
    private bool bulkUpdate;
    private string statusText = "Noch keine Scan-Sitzung ausgewählt.";

    public FoundFilesViewModel(AppServices services, AppState state)
        : base("Gefundene Dateien", "Alle erkannten Dateien im Überblick – mit Einschätzung der Wiederherstellungschance.")
    {
        this.services = services;
        this.state = state;
        RefreshCommand = new RelayCommand(() => _ = LoadAsync());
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

    public ObservableCollection<FoundFileRowViewModel> Files { get; } = [];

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

    public int VisibleCount => Files.Count(item => item.IsVisible);

    public int SelectedCount => Files.Count(item => item.IsSelected);

    public string SelectedText => $"{SelectedCount:N0} ausgewählt";

    public override void OnNavigatedTo() => _ = LoadAsync();

    private bool HasMatchingSource => state.Source is not null && state.Source.Key == state.ResultsSourceKey;

    private bool CanOpenPreview() => HasMatchingSource && Files.Any(item => item.IsSelected && item.Entry is not null);

    private bool CanOpenRecovery() => HasMatchingSource && Files.Any(item => item.IsSelected);

    private async Task LoadAsync()
    {
        state.SelectedEntry = null;
        state.SelectedEntries = Array.Empty<FileSystemEntry>();
        state.SelectedCarvedFiles = Array.Empty<StoredCarvedFile>();
        Files.Clear();

        if (state.LastSessionId is not { } id)
        {
            StatusText = "Es gibt noch keine Scan-Ergebnisse.";
            state.ResultsSourceKey = null;
            NotifyCounts();

            return;
        }

        IsLoading = true;
        bulkUpdate = true;

        try
        {
            var session = services.Sessions.Load(id);

            if (session is null)
            {
                StatusText = "Die Scan-Sitzung wurde nicht gefunden.";

                return;
            }

            state.ResultsSourceKey = session.SourceKey;

            var count = 0;

            await foreach (var item in services.Sessions.ReadItemsAsync(id))
            {
                Attach(new FoundFileRowViewModel(item.Entry, RecoverabilityEvaluator.Evaluate(item.Entry)));
                count++;
            }

            await foreach (var carved in services.Sessions.ReadCarvedAsync(id))
            {
                Attach(FoundFileRowViewModel.FromCarved(carved));
                count++;
            }

            StatusText = HasMatchingSource
                ? $"{session.SourceName}  ·  {session.Created:dd.MM.yyyy HH:mm}  ·  {count:N0} Funde. Die Einschätzung ist eine technische Prognose, keine Erfolgsgarantie."
                : $"{session.SourceName}  ·  {count:N0} Funde geladen. Wähle die ursprüngliche Scanquelle erneut aus, bevor du Vorschau oder Wiederherstellung verwendest.";
        }
        catch (Exception exception) when (exception is IOException or JsonException)
        {
            StatusText = "Ergebnisse konnten nicht gelesen werden: " + exception.Message;
        }
        finally
        {
            bulkUpdate = false;
            IsLoading = false;
            ApplyFilter();
        }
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

        Files.Add(row);
    }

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
            foreach (var file in Files.Where(item => item.IsVisible && item.IsSelectable))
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
        foreach (var file in Files)
        {
            file.IsVisible = string.IsNullOrWhiteSpace(filter)
                || file.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)
                || file.Path.Contains(filter, StringComparison.OrdinalIgnoreCase)
                || file.FileSystem.Contains(filter, StringComparison.OrdinalIgnoreCase)
                || file.TypeText.Contains(filter, StringComparison.OrdinalIgnoreCase);
        }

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
    private bool isVisible = true;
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

    public bool IsVisible
    {
        get => isVisible;
        set => SetProperty(ref isVisible, value);
    }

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
