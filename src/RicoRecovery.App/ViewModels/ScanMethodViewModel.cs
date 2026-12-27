using System.IO;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Input;
using RicoRecovery.App.Mvvm;
using RicoRecovery.App.Services;
using RicoRecovery.Core.Formatting;
using RicoRecovery.Core.Models;
using RicoRecovery.Storage.Partitioning;

namespace RicoRecovery.App.ViewModels;

public sealed class ScanMethodViewModel : PageViewModel
{
    private readonly AppServices services;
    private readonly AppState state;
    private ScanMethod selectedMethod = ScanMethod.QuickScan;
    private ScanSource? source;
    private ScanSession? resumable;
    private bool suppress;
    private int scopeVersion;

    public ScanMethodViewModel(AppServices services, AppState state)
        : base("Scanverfahren wählen", "Wähle, wie der Datenträger untersucht werden soll.")
    {
        this.services = services;
        this.state = state;

        Methods =
        [
            new MethodCardViewModel(
                ScanMethod.QuickScan,
                "Schnellscan",
                "Analysiert vorhandene Dateisystemstrukturen (MFT, FAT, Verzeichnisse). Findet gelöschte Dateieinträge mit Namen und Ordnerpfad.",
                "\uE945",
                [new ChipViewModel("Dauer: Minuten", "Neutral"), new ChipViewModel("Namen bleiben erhalten", "Success")]),
            new MethodCardViewModel(
                ScanMethod.DeepScan,
                "Tiefenscan",
                "Durchsucht den Datenträger sektorweise nach Dateisignaturen (JPG, PNG, PDF, MP4, ZIP und weitere). Für formatierte oder beschädigte Datenträger.",
                "\uE721",
                [new ChipViewModel("Dauer: Stunden", "Neutral"), new ChipViewModel("Dateinamen gehen meist verloren", "Warning")]),
            new MethodCardViewModel(
                ScanMethod.PartitionAnalysis,
                "Partitionsanalyse",
                "Sucht verlorene Partitionen (MBR/GPT) und frühere Dateisystemstrukturen. Die Partitionstabelle wird nicht verändert.",
                "\uEDA2",
                [new ChipViewModel("Dauer: Minuten", "Neutral"), new ChipViewModel("Nur lesend", "Success")])
        ];

        foreach (var card in Methods)
        {
            card.PropertyChanged += OnCardChanged;
        }

        state.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(AppState.IsBusy))
            {
                resumable = FindResumable();
                RaiseAll();
                CommandManager.InvalidateRequerySuggested();
            }
        };

        StartCommand = new RelayCommand(Start, () => source is not null && !state.IsBusy);
        ResumeCommand = new RelayCommand(Resume, () => resumable is not null && !state.IsBusy);
    }

    public ObservableCollection<MethodCardViewModel> Methods { get; }

    public ObservableCollection<ScopeOptionViewModel> Scopes { get; } = [];

    public ICommand StartCommand { get; }

    public ICommand ResumeCommand { get; }

    public bool ShowScope => selectedMethod == ScanMethod.DeepScan && Scopes.Count > 1;

    public bool IsBusy => state.IsBusy;

    public bool ShowSsdHint => source?.Disk?.IsSolidState == true;

    public string SourceText => source is null
        ? "Keine Quelle gewählt."
        : $"{source.DisplayName} · {SizeFormatter.Format(source.Length)}";

    public string StartText => selectedMethod switch
    {
        ScanMethod.QuickScan => "Schnellscan starten",
        ScanMethod.DeepScan => "Tiefenscan starten",
        _ => "Partitionsanalyse starten"
    };

    public string ResumeText => resumable is null
        ? string.Empty
        : $"Ein Tiefenscan vom {resumable.Created:dd.MM.yyyy HH:mm} wurde bei {resumable.Progress:P0} unterbrochen und kann fortgesetzt werden.";

    public bool HasResumable => resumable is not null;

    public override void OnNavigatedTo()
    {
        source = state.Source;

        suppress = true;

        foreach (var card in Methods)
        {
            card.IsSelected = card.Method == state.PreferredMethod;
        }

        suppress = false;
        selectedMethod = state.PreferredMethod;

        resumable = FindResumable();

        RaiseAll();
        _ = LoadScopesAsync();
    }

    private ScanSession? FindResumable()
    {
        if (source is null || state.IsBusy)
        {
            return null;
        }

        try
        {
            return services.Sessions.List().FirstOrDefault(session => session.CanResume && session.SourceKey == source.Key);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private async Task LoadScopesAsync()
    {
        var version = ++scopeVersion;
        Scopes.Clear();

        if (source is null)
        {
            RaiseAll();

            return;
        }

        var whole = new ScopeOptionViewModel($"Gesamter Datenträger ({SizeFormatter.Format(source.Length)})", 0, source.Length, true) { IsSelected = true };
        Scopes.Add(whole);

        if (source.IsImage || services.Topology.IsAdministrator)
        {
            try
            {
                using var block = await source.OpenAsync(CancellationToken.None).ConfigureAwait(true);
                var table = await PartitionTableReader.ReadAsync(block).ConfigureAwait(true);

                if (version != scopeVersion)
                {
                    return;
                }

                foreach (var partition in table.Partitions)
                {
                    Scopes.Add(new ScopeOptionViewModel(
                        $"Partition {partition.Index} ({partition.TypeDescription}, {SizeFormatter.Format(partition.Length)})",
                        partition.StartOffset,
                        partition.Length,
                        false));
                }
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
            }
        }

        RaiseAll();
    }

    private void OnCardChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (suppress || e.PropertyName != nameof(MethodCardViewModel.IsSelected) || sender is not MethodCardViewModel card || !card.IsSelected)
        {
            return;
        }

        selectedMethod = card.Method;
        state.PreferredMethod = card.Method;
        RaiseAll();
    }

    private void Start()
    {
        if (source is null)
        {
            return;
        }

        DeepScanOptions? options = null;
        var scope = Scopes.FirstOrDefault(candidate => candidate.IsSelected);

        if (selectedMethod == ScanMethod.DeepScan && scope is { IsWhole: false })
        {
            options = new DeepScanOptions(scope.Offset, scope.Length, 0, []);
        }

        state.PendingScan = new ScanRequest(source, selectedMethod, options);
        state.Navigate(PageId.ScanProgress);
    }

    private void Resume()
    {
        if (resumable is null)
        {
            return;
        }

        state.PendingResume = resumable.Id;
        state.Navigate(PageId.ScanProgress);
    }

    private void RaiseAll()
    {
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(ShowScope));
        OnPropertyChanged(nameof(ShowSsdHint));
        OnPropertyChanged(nameof(SourceText));
        OnPropertyChanged(nameof(StartText));
        OnPropertyChanged(nameof(ResumeText));
        OnPropertyChanged(nameof(HasResumable));
    }
}
