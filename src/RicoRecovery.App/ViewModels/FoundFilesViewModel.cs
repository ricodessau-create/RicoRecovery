using System.IO;
using System.Collections.ObjectModel;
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
    private string statusText = "Noch keine Scan-Sitzung ausgewählt.";

    public FoundFilesViewModel(AppServices services, AppState state)
        : base("Gefundene Dateien", "Alle erkannten Dateien im Überblick – mit Einschätzung der Wiederherstellungschance.")
    {
        this.services = services;
        this.state = state;
        RefreshCommand = new RelayCommand(() => _ = LoadAsync());
        SelectAllCommand = new RelayCommand(() => SetAllSelected(true), () => Files.Count > 0);
        ClearSelectionCommand = new RelayCommand(() => SetAllSelected(false), () => SelectedCount > 0);
        PreviewCommand = new RelayCommand(OpenPreview, () => state.Source?.Key == state.ResultsSourceKey && Files.Any(item => item.IsSelected && item.Entry is not null));
        RecoveryCommand = new RelayCommand(OpenRecovery, () => state.Source?.Key == state.ResultsSourceKey && SelectedCount > 0);
        state.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(AppState.Source) or nameof(AppState.ResultsSourceKey))
            {
                ((RelayCommand)PreviewCommand).RaiseCanExecuteChanged();
                ((RelayCommand)RecoveryCommand).RaiseCanExecuteChanged();
            }
        };
    }

    public ObservableCollection<FoundFileRowViewModel> Files { get; } = [];
    public ICommand RefreshCommand { get; }
    public ICommand SelectAllCommand { get; }
    public ICommand ClearSelectionCommand { get; }
    public ICommand PreviewCommand { get; }
    public ICommand RecoveryCommand { get; }
    public bool IsLoading { get => isLoading; private set => SetProperty(ref isLoading, value); }
    public string StatusText { get => statusText; private set => SetProperty(ref statusText, value); }
    public string Filter
    {
        get => filter;
        set { if (SetProperty(ref filter, value)) ApplyFilter(); }
    }
    public bool SelectAll
    {
        get => selectAll;
        set { if (SetProperty(ref selectAll, value)) SetAllSelected(value); }
    }
    public int TotalCount => Files.Count;
    public int VisibleCount => Files.Count(item => item.IsVisible);
    public int SelectedCount => Files.Count(item => item.IsSelected);
    public string SelectedText => $"{SelectedCount:N0} ausgewählt";

    public override void OnNavigatedTo() => _ = LoadAsync();

    private async Task LoadAsync()
    {
        if (state.LastSessionId is not { } id)
        {
            StatusText = "Es gibt noch keine Scan-Ergebnisse.";
            state.ResultsSourceKey = null;
            state.SelectedEntry = null;
            state.SelectedEntries = Array.Empty<FileSystemEntry>();
            state.SelectedCarvedFiles = Array.Empty<StoredCarvedFile>();
            Files.Clear();
            NotifyCounts();
            return;
        }

        IsLoading = true;
        state.SelectedEntry = null;
        state.SelectedEntries = Array.Empty<FileSystemEntry>();
        state.SelectedCarvedFiles = Array.Empty<StoredCarvedFile>();
        Files.Clear();
        try
        {
            var session = services.Sessions.Load(id);
            if (session is null)
            {
                StatusText = "Die Scan-Sitzung wurde nicht gefunden.";
                return;
            }
            state.ResultsSourceKey = session.SourceKey;
            if (state.Source?.Key != session.SourceKey)
            {
                StatusText = "Die Ergebnisse gehören zu einer anderen Quelle. Wähle den ursprünglichen Datenträger oder das ursprüngliche Abbild erneut aus, bevor du Vorschau oder Wiederherstellung verwendest.";
            }

            var count = 0;
            await foreach (var item in services.Sessions.ReadItemsAsync(id))
            {
                var assessment = RecoverabilityEvaluator.Evaluate(item.Entry);
                var row = new FoundFileRowViewModel(item.Entry, assessment);
                row.PropertyChanged += (_, args) =>
                {
                    if (args.PropertyName == nameof(FoundFileRowViewModel.IsSelected))
                        NotifyCounts();
                };
                Files.Add(row);
                count++;
            }

            await foreach (var carved in services.Sessions.ReadCarvedAsync(id))
            {
                var row = FoundFileRowViewModel.FromCarved(carved);
                row.PropertyChanged += (_, args) =>
                {
                    if (args.PropertyName == nameof(FoundFileRowViewModel.IsSelected))
                        NotifyCounts();
                };
                Files.Add(row);
                count++;
            }

            StatusText = state.Source?.Key == session.SourceKey
                ? $"{session.SourceName}  ·  {session.Created:dd.MM.yyyy HH:mm}  ·  {count:N0} Funde. Die Einschätzung ist eine technische Prognose, keine Erfolgsgarantie."
                : $"{session.SourceName}  ·  {count:N0} Funde geladen. Wähle die ursprüngliche Scanquelle erneut aus, bevor du Vorschau oder Wiederherstellung verwendest.";
            ApplyFilter();
            NotifyCounts();
        }
        catch (IOException exception)
        {
            StatusText = "Ergebnisse konnten nicht gelesen werden: " + exception.Message;
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void OpenRecovery()
    {
        if (state.Source?.Key != state.ResultsSourceKey)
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
        if (state.Source?.Key != state.ResultsSourceKey)
        {
            StatusText = "Wähle zuerst die ursprüngliche Scanquelle erneut aus.";
            return;
        }
        var selected = Files.FirstOrDefault(item => item.IsSelected && item.Entry is not null);
        if (selected?.Entry is null) return;
        state.SelectedEntry = selected.Entry;
        state.Navigate(PageId.Preview);
    }

    private void SetAllSelected(bool value)
    {
        foreach (var file in Files.Where(item => item.IsVisible && item.IsSelectable))
            file.IsSelected = value;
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

    private void NotifyCounts()
    {
        OnPropertyChanged(nameof(TotalCount));
        OnPropertyChanged(nameof(VisibleCount));
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(SelectedText));
        ((RelayCommand)SelectAllCommand).RaiseCanExecuteChanged();
        ((RelayCommand)ClearSelectionCommand).RaiseCanExecuteChanged();
        ((RelayCommand)PreviewCommand).RaiseCanExecuteChanged();
        ((RelayCommand)RecoveryCommand).RaiseCanExecuteChanged();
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
        SizeText = SizeFormatter.Format(carved.Length);
        TypeText = System.IO.Path.GetExtension(Name).TrimStart('.').ToUpperInvariant();
        StateText = "Signaturfund";
        FileSystem = "Tiefenscan";
        Condition = Assessment.Title;
        ConditionDetail = string.Join(" ", Assessment.Reasons);
        IsSelectable = carved.Length > 0;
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

    public FileSystemEntry? Entry { get; }
    public StoredCarvedFile? Carved { get; }
    public RecoverabilityAssessment? Assessment { get; }
    public string Name { get; }
    public string Path { get; }
    public string SizeText { get; }
    public string TypeText { get; }
    public string StateText { get; }
    public string FileSystem { get; }
    public string Condition { get; }
    public string ConditionDetail { get; }
    public bool IsSelectable { get; }
    public bool IsVisible { get => isVisible; set => SetProperty(ref isVisible, value); }
    public bool IsSelected
    {
        get => isSelected;
        set { if (IsSelectable) SetProperty(ref isSelected, value); }
    }
}
