using System.IO;
using System.Collections.ObjectModel;
using System.Windows.Input;
using RicoRecovery.App.Mvvm;
using RicoRecovery.App.Services;
using RicoRecovery.Core.Formatting;
using RicoRecovery.Core.Models;
using RicoRecovery.Core.Safety;
using RicoRecovery.Storage;
using RicoRecovery.Storage.Partitioning;

namespace RicoRecovery.App.ViewModels;

public sealed class DiskSelectionViewModel : PageViewModel
{
    private readonly AppServices services;
    private readonly AppState state;
    private readonly bool isAdministrator;
    private SourceItemViewModel? selectedSource;
    private bool isLoading;
    private bool confirmedCorrectDisk;
    private string? errorText;
    private string partitionNote = string.Empty;
    private int detailVersion;

    public DiskSelectionViewModel(AppServices services, AppState state)
        : base(
            "Datenträger auswählen",
            "Wähle den Datenträger oder das Abbild, das untersucht werden soll. Der Zugriff erfolgt ausschließlich lesend.")
    {
        this.services = services;
        this.state = state;
        isAdministrator = services.Topology.IsAdministrator;

        RefreshCommand = new AsyncRelayCommand(RefreshAsync);
        OpenImageCommand = new RelayCommand(OpenImage);
        CreateImageCommand = new RelayCommand(CreateImage, () => selectedSource?.Source.Disk is not null);
        ContinueCommand = new RelayCommand(Continue, ComputeCanContinue);
        RestartAsAdministratorCommand = new RelayCommand(RestartAsAdministrator);
    }

    public ObservableCollection<SourceItemViewModel> Sources { get; } = [];

    public ObservableCollection<DetailRow> Details { get; } = [];

    public ObservableCollection<string> Partitions { get; } = [];

    public ObservableCollection<SafetyFindingViewModel> Findings { get; } = [];

    public ICommand RefreshCommand { get; }

    public ICommand OpenImageCommand { get; }

    public ICommand CreateImageCommand { get; }

    public ICommand ContinueCommand { get; }

    public ICommand RestartAsAdministratorCommand { get; }

    public SourceItemViewModel? SelectedSource
    {
        get => selectedSource;
        set
        {
            if (!SetProperty(ref selectedSource, value))
            {
                return;
            }

            OnPropertyChanged(nameof(HasSelection));
            OnPropertyChanged(nameof(NoSelection));
            OnPropertyChanged(nameof(RequiresDiskConfirmation));
            OnPropertyChanged(nameof(ShowAdminHint));
            CommandManager.InvalidateRequerySuggested();
            _ = LoadDetailsAsync(value);
        }
    }

    public bool HasSelection => selectedSource is not null;

    public bool NoSelection => selectedSource is null;

    public bool RequiresDiskConfirmation => selectedSource is { IsImage: false };

    public bool ShowAdminHint => selectedSource is { IsImage: false } && !isAdministrator;

    public bool IsLoading
    {
        get => isLoading;
        private set => SetProperty(ref isLoading, value);
    }

    public bool ConfirmedCorrectDisk
    {
        get => confirmedCorrectDisk;
        set => SetProperty(ref confirmedCorrectDisk, value);
    }

    public string? ErrorText
    {
        get => errorText;
        private set => SetProperty(ref errorText, value);
    }

    public string PartitionNote
    {
        get => partitionNote;
        private set => SetProperty(ref partitionNote, value);
    }

    public override void OnNavigatedTo()
    {
        if (Sources.Count == 0)
        {
            _ = RefreshAsync();
        }
    }

    private async Task RefreshAsync()
    {
        IsLoading = true;
        ErrorText = null;

        try
        {
            var images = Sources.Where(item => item.IsImage).ToList();
            var disks = await services.Disks.EnumerateAsync().ConfigureAwait(true);
            var systemDisks = services.Topology.SystemDiskIndices;
            var previousKey = selectedSource?.Source.Key;

            SelectedSource = null;
            Sources.Clear();

            foreach (var disk in disks)
            {
                Sources.Add(SourceItemViewModel.FromDisk(disk, systemDisks));
            }

            foreach (var image in images)
            {
                Sources.Add(image);
            }

            SelectedSource = Sources.FirstOrDefault(item => item.Source.Key == previousKey);
        }
        catch (Exception exception)
        {
            ErrorText = "Die Datenträger konnten nicht ermittelt werden: " + exception.Message;
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void CreateImage()
    {
        if (selectedSource?.Source is not { Disk: not null } source)
        {
            ErrorText = "Wähle zuerst einen physischen Datenträger aus.";
            return;
        }

        state.Source = source;
        state.Navigate(PageId.Images);
    }

    private void OpenImage()
    {
        var source = ImagePicker.Pick(out var error);
        ErrorText = error;

        if (source is null)
        {
            return;
        }

        var existing = Sources.FirstOrDefault(item => item.Source.Key == source.Key);

        if (existing is null)
        {
            existing = SourceItemViewModel.FromImage(source);
            Sources.Add(existing);
        }

        SelectedSource = existing;
    }

    private async Task LoadDetailsAsync(SourceItemViewModel? item)
    {
        var version = ++detailVersion;

        Details.Clear();
        Partitions.Clear();
        Findings.Clear();
        ConfirmedCorrectDisk = false;
        PartitionNote = string.Empty;

        if (item is null)
        {
            return;
        }

        foreach (var row in BuildDetails(item))
        {
            Details.Add(row);
        }

        if (item.Source.Disk is { } disk)
        {
            foreach (var finding in services.Safety.EvaluateSource(disk, true).Findings.Where(candidate => candidate.Code != "NOT_ADMIN"))
            {
                var viewModel = new SafetyFindingViewModel(finding);
                viewModel.PropertyChanged += (_, _) => CommandManager.InvalidateRequerySuggested();
                Findings.Add(viewModel);
            }
        }

        if (!item.IsImage && !isAdministrator)
        {
            PartitionNote = "Die Partitionen lassen sich nur mit Administratorrechten lesen.";

            return;
        }

        PartitionNote = "Partitionen werden gelesen …";

        try
        {
            using var block = await item.Source.OpenAsync(CancellationToken.None).ConfigureAwait(true);
            var table = await PartitionTableReader.ReadAsync(block).ConfigureAwait(true);

            if (version != detailVersion)
            {
                return;
            }

            var encryptedCount = 0;

            foreach (var partition in table.Partitions)
            {
                var name = string.IsNullOrWhiteSpace(partition.Name) ? string.Empty : $" · {partition.Name}";
                var encryption = await EncryptionProbe.ProbeAsync(block, partition.StartOffset).ConfigureAwait(true);

                if (version != detailVersion)
                {
                    return;
                }

                var lockNote = string.Empty;

                if (encryption == EncryptionKind.BitLocker)
                {
                    encryptedCount++;
                    lockNote = " · BitLocker-verschlüsselt";
                }

                Partitions.Add(
                    $"{partition.Index} · {partition.TypeDescription} · {SizeFormatter.Format(partition.Length)} · Beginn {SizeFormatter.Format(partition.StartOffset)}{name}{lockNote}");
            }

            var scheme = table.Scheme switch
            {
                PartitionScheme.Mbr => "MBR",
                PartitionScheme.Gpt => "GPT",
                _ => "keine Partitionstabelle erkannt"
            };

            PartitionNote = $"Partitionsschema: {scheme}" + (table.Warnings.Count > 0 ? " · " + string.Join(" ", table.Warnings) : string.Empty);

            if (encryptedCount > 0)
            {
                PartitionNote += " · Achtung: BitLocker-verschlüsselte Partitionen sind ohne Entsperren oder Wiederherstellungsschlüssel nicht lesbar. Ein Scan findet darin keine verwertbaren Dateien.";
            }
        }
        catch (Exception exception)
        {
            if (version == detailVersion)
            {
                PartitionNote = "Die Partitionen konnten nicht gelesen werden: " + exception.Message;
            }
        }
    }

    private static List<DetailRow> BuildDetails(SourceItemViewModel item)
    {
        var rows = new List<DetailRow>();

        if (item.Source.Disk is { } disk)
        {
            rows.Add(new DetailRow("Hersteller", Fallback(disk.Vendor)));
            rows.Add(new DetailRow("Modell", Fallback(disk.Model)));
            rows.Add(new DetailRow("Seriennummer", Fallback(disk.SerialNumber)));
            rows.Add(new DetailRow("Datenträgergröße", $"{SizeFormatter.Format(disk.SizeBytes)} ({disk.SizeBytes:N0} Bytes)"));
            rows.Add(new DetailRow("Schnittstelle", DiskFormatting.Bus(disk.BusType)));
            rows.Add(new DetailRow("Medientyp", disk.IsRemovable ? "Wechseldatenträger" : "Fest eingebaut"));
            rows.Add(new DetailRow("Bauart", DiskFormatting.Media(disk)));
            rows.Add(new DetailRow("Sektorgröße", $"{disk.SectorSize} Bytes"));
            rows.Add(new DetailRow("Datenträgerstatus", "Online"));
        }
        else
        {
            rows.Add(new DetailRow("Dateiname", item.Source.DisplayName));
            rows.Add(new DetailRow("Pfad", item.Source.ImagePath ?? string.Empty));
            rows.Add(new DetailRow("Größe", $"{SizeFormatter.Format(item.Source.Length)} ({item.Source.Length:N0} Bytes)"));
            rows.Add(new DetailRow("Sektorgröße", "512 Bytes (Annahme für Abbilder)"));
            rows.Add(new DetailRow("Zugriff", "Nur lesend"));
        }

        return rows;
    }

    private static string Fallback(string value) => string.IsNullOrWhiteSpace(value) ? "nicht verfügbar" : value;

    private bool ComputeCanContinue()
    {
        if (selectedSource is null)
        {
            return false;
        }

        if (selectedSource.IsImage)
        {
            return true;
        }

        if (!isAdministrator || !confirmedCorrectDisk)
        {
            return false;
        }

        var report = new SafetyReport(Findings.Select(finding => finding.Finding).ToList());
        var acknowledged = Findings.Where(finding => finding.IsAcknowledged).Select(finding => finding.Code).ToHashSet();

        return report.CanProceed(acknowledged);
    }

    private void Continue()
    {
        if (selectedSource is null)
        {
            return;
        }

        state.Source = selectedSource.Source;
        state.Navigate(PageId.ScanMethods);
    }

    private void RestartAsAdministrator()
    {
        if (!ElevationService.TryRestartAsAdministrator(out var error))
        {
            ErrorText = error;
        }
    }
}
