using System.IO;
using Microsoft.Win32;
using System.Windows.Input;
using RicoRecovery.App.Mvvm;
using RicoRecovery.App.Services;
using RicoRecovery.Core.Evaluation;
using RicoRecovery.Core.Models;
using RicoRecovery.Core.Safety;
using RicoRecovery.Recovery.Restore;

namespace RicoRecovery.App.ViewModels;

public sealed class RecoveryViewModel : PageViewModel
{
    private readonly AppServices services;
    private readonly AppState state;
    private string destination = string.Empty;
    private string status = "Wähle einen Zielordner auf einem anderen physischen Datenträger.";
    private string safetyText = string.Empty;
    private string resultText = string.Empty;
    private bool acknowledgeWarnings;
    private bool includePartiallyDamaged;
    private bool isRunning;
    private double progress;
    private SafetyReport? safetyReport;
    private CancellationTokenSource? cancellation;

    public RecoveryViewModel(AppServices services, AppState state)
        : base("Wiederherstellung", "Gerettete Dateien werden ausschließlich in den gewählten Zielordner geschrieben.")
    {
        this.services = services;
        this.state = state;
        BrowseCommand = new RelayCommand(ChooseDestination, () => !IsRunning);
        StartCommand = new RelayCommand(() => _ = StartAsync(), CanStart);
        BackCommand = new RelayCommand(() => state.Navigate(PageId.FoundFiles), () => !IsRunning);
        CancelCommand = new RelayCommand(() => cancellation?.Cancel(), () => IsRunning);
    }

    public ICommand BrowseCommand { get; }

    public ICommand StartCommand { get; }

    public ICommand BackCommand { get; }

    public ICommand CancelCommand { get; }

    public string Destination
    {
        get => destination;
        private set => SetProperty(ref destination, value);
    }

    public string Status
    {
        get => status;
        private set => SetProperty(ref status, value);
    }

    public string SafetyText
    {
        get => safetyText;
        private set => SetProperty(ref safetyText, value);
    }

    public string ResultText
    {
        get => resultText;
        private set => SetProperty(ref resultText, value);
    }

    public bool AcknowledgeWarnings
    {
        get => acknowledgeWarnings;
        set
        {
            if (SetProperty(ref acknowledgeWarnings, value))
            {
                RaiseStartChanged();
            }
        }
    }

    public bool IncludePartiallyDamaged
    {
        get => includePartiallyDamaged;
        set => SetProperty(ref includePartiallyDamaged, value);
    }

    public bool IsRunning
    {
        get => isRunning;
        private set
        {
            if (SetProperty(ref isRunning, value))
            {
                RaiseStartChanged();
            }
        }
    }

    public double Progress
    {
        get => progress;
        private set => SetProperty(ref progress, value);
    }

    public int SelectedCount => state.SelectedEntries.Count + state.SelectedCarvedFiles.Count;

    public override void OnNavigatedTo()
    {
        OnPropertyChanged(nameof(SelectedCount));
        EvaluateSafety();
    }

    private void ChooseDestination()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Wiederherstellungs-Zielordner auswählen",
            Multiselect = false
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        Destination = dialog.FolderName;
        AcknowledgeWarnings = false;
        ResultText = string.Empty;
        Progress = 0;
        EvaluateSafety();
    }

    private IReadOnlyCollection<int> SourceDiskIndices(ScanSource source) =>
        source.Disk is { } disk
            ? new[] { disk.Index }
            : source.ImagePath is { } imagePath
                ? services.Topology.DiskIndicesOfPath(imagePath)
                : Array.Empty<int>();

    private SafetyReport? EvaluateSafety()
    {
        if (string.IsNullOrWhiteSpace(Destination) || state.Source is not { } source)
        {
            safetyReport = null;
            SafetyText = "Bitte wähle zuerst einen Zielordner und stelle sicher, dass die ursprüngliche Scanquelle ausgewählt ist.";
            RaiseStartChanged();

            return null;
        }

        var report = services.Safety.EvaluateDestination(
            Destination,
            SourceDiskIndices(source),
            source.ImagePath,
            RequiredBytes());

        safetyReport = report;

        SafetyText = report.Findings.Count == 0
            ? "Zielprüfung erfolgreich: keine Sicherheitswarnungen."
            : string.Join(Environment.NewLine, report.Findings.Select(finding => $"{SeverityLabel(finding.Severity)}: {finding.Message}"));

        RaiseStartChanged();

        return report;
    }

    private long RequiredBytes()
    {
        long total = 0;

        foreach (var size in state.SelectedEntries.Select(entry => entry.Size).Concat(state.SelectedCarvedFiles.Select(file => file.Length)))
        {
            total = size > long.MaxValue - total ? long.MaxValue : total + Math.Max(0, size);
        }

        return total;
    }

    private static string SeverityLabel(SafetySeverity severity) => severity switch
    {
        SafetySeverity.Block => "Gesperrt",
        SafetySeverity.Warning => "Warnung",
        _ => "Hinweis"
    };

    private void RaiseStartChanged()
    {
        ((RelayCommand)StartCommand).RaiseCanExecuteChanged();
        ((RelayCommand)BrowseCommand).RaiseCanExecuteChanged();
        ((RelayCommand)BackCommand).RaiseCanExecuteChanged();
        ((RelayCommand)CancelCommand).RaiseCanExecuteChanged();
    }

    private bool CanStart()
    {
        if (IsRunning || state.IsBusy || SelectedCount == 0 || string.IsNullOrWhiteSpace(Destination) || state.Source is null || state.Source.Key != state.ResultsSourceKey)
        {
            return false;
        }

        return safetyReport is { IsBlocked: false } report
            && (report.PendingAcknowledgements(new HashSet<string>()).Count == 0 || AcknowledgeWarnings);
    }

    private async Task StartAsync()
    {
        var report = EvaluateSafety();

        if (report is null || report.IsBlocked)
        {
            Status = "Wiederherstellung gesperrt. Bitte behebe die Sicherheitsprobleme.";

            return;
        }

        if (report.PendingAcknowledgements(new HashSet<string>()).Count > 0 && !AcknowledgeWarnings)
        {
            Status = "Bitte bestätige die angezeigten Sicherheitswarnungen.";

            return;
        }

        if (state.Source is not { } source || source.Key != state.ResultsSourceKey || state.LastSessionId is not { } sessionId)
        {
            Status = "Die ursprüngliche Scanquelle oder Sitzung ist nicht verfügbar. Bitte wähle den Datenträger erneut und scanne erneut.";

            return;
        }

        IsRunning = true;
        state.IsRecoveryRunning = true;
        cancellation = new CancellationTokenSource();

        var token = cancellation.Token;

        Progress = 0;
        ResultText = string.Empty;
        Status = "Wiederherstellung läuft …";

        try
        {
            using var block = await source.OpenAsync(token);

            var acknowledged = report.Findings
                .Where(finding => finding.RequiresAcknowledgement)
                .Select(finding => finding.Code)
                .ToHashSet(StringComparer.Ordinal);

            var options = new RecoveryOptions(
                Destination,
                PreserveStructure: true,
                ComputeHash: true,
                SkipDuplicates: true,
                IncludePartiallyDamaged,
                SourceDiskIndices(source),
                source.ImagePath,
                acknowledged);

            var items = state.SelectedEntries
                .Select(entry => new RecoveryItem(entry, RecoverabilityEvaluator.Evaluate(entry)))
                .ToList();

            var fileShare = SelectedCount == 0 ? 0 : 100.0 * state.SelectedEntries.Count / SelectedCount;
            var reporter = new Progress<ScanProgress>(value => Progress = Math.Clamp(value.Fraction * fileShare, 0, 100));
            var carvedReporter = new Progress<ScanProgress>(value => Progress = Math.Clamp(fileShare + value.Fraction * (100 - fileShare), 0, 100));
            var carvedFiles = state.SelectedCarvedFiles;
            var writer = new RecoveryWriter(services.Safety);

            var fileReport = items.Count == 0
                ? new RecoveryReport(Array.Empty<RecoveryFileResult>(), 0, 0, 0, 0)
                : await Task.Run(() => writer.RecoverAsync(block, items, options, reporter, token), token);

            var carvedReport = carvedFiles.Count == 0
                ? new RecoveryReport(Array.Empty<RecoveryFileResult>(), 0, 0, 0, 0)
                : await Task.Run(() => writer.RecoverCarvedAsync(block, carvedFiles, options, token, carvedReporter), token);

            var recovery = new RecoveryReport(
                fileReport.Files.Concat(carvedReport.Files).ToList(),
                fileReport.BytesWritten + carvedReport.BytesWritten,
                fileReport.Recovered + carvedReport.Recovered,
                fileReport.Failed + carvedReport.Failed,
                fileReport.Skipped + carvedReport.Skipped);

            await services.Runner.RecordRecoveryAsync(sessionId, recovery, CancellationToken.None);

            ResultText = $"{recovery.Recovered:N0} wiederhergestellt · {recovery.Failed:N0} fehlgeschlagen · {recovery.Skipped:N0} übersprungen · {recovery.BytesWritten:N0} Bytes geschrieben.";
            Status = recovery.Failed == 0 ? "Wiederherstellung abgeschlossen." : "Wiederherstellung mit Fehlern abgeschlossen.";
            Progress = 100;
        }
        catch (OperationCanceledException)
        {
            Status = "Wiederherstellung abgebrochen. Bereits vollständig geschriebene Dateien bleiben im Zielordner erhalten.";
        }
        catch (Exception exception)
        {
            Status = "Wiederherstellung fehlgeschlagen: " + exception.Message;
        }
        finally
        {
            cancellation?.Dispose();
            cancellation = null;
            IsRunning = false;
            state.IsRecoveryRunning = false;
        }
    }
}
