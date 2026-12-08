using System.IO;
using Microsoft.Win32;
using System.Windows.Input;
using RicoRecovery.App.Mvvm;
using RicoRecovery.App.Services;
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
    private CancellationTokenSource? cancellation;
    private SafetyReport? safetyReport;

    public RecoveryViewModel(AppServices services, AppState state)
        : base("Wiederherstellung", "Gerettete Dateien werden ausschließlich in den gewählten Zielordner geschrieben.")
    {
        this.services = services;
        this.state = state;
        BrowseCommand = new RelayCommand(ChooseDestination);
        StartCommand = new RelayCommand(() => _ = StartAsync(), CanStart);
        BackCommand = new RelayCommand(() => state.Navigate(PageId.FoundFiles));
        CancelCommand = new RelayCommand(() => cancellation?.Cancel(), () => IsRunning);
    }

    public ICommand BrowseCommand { get; }
    public ICommand StartCommand { get; }
    public ICommand BackCommand { get; }
    public ICommand CancelCommand { get; }
    public string Destination { get => destination; private set => SetProperty(ref destination, value); }
    public string Status { get => status; private set => SetProperty(ref status, value); }
    public string SafetyText { get => safetyText; private set => SetProperty(ref safetyText, value); }
    public string ResultText { get => resultText; private set => SetProperty(ref resultText, value); }
    public bool AcknowledgeWarnings
    {
        get => acknowledgeWarnings;
        set { if (SetProperty(ref acknowledgeWarnings, value)) ((RelayCommand)StartCommand).RaiseCanExecuteChanged(); }
    }
    public bool IncludePartiallyDamaged
    {
        get => includePartiallyDamaged;
        set => SetProperty(ref includePartiallyDamaged, value);
    }
    public bool IsRunning { get => isRunning; private set { if (SetProperty(ref isRunning, value)) ((RelayCommand)StartCommand).RaiseCanExecuteChanged(); } }
    public double Progress { get => progress; private set => SetProperty(ref progress, value); }
    public int SelectedCount => state.SelectedEntries.Count + state.SelectedCarvedFiles.Count;

    public override void OnNavigatedTo()
    {
        OnPropertyChanged(nameof(SelectedCount));
        RefreshSafety();
    }

    private void ChooseDestination()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Wiederherstellungs-Zielordner auswählen",
            Multiselect = false
        };
        if (dialog.ShowDialog() == true)
        {
            Destination = dialog.FolderName;
            AcknowledgeWarnings = false;
            RefreshSafety();
        }
    }

    private SafetyReport? EvaluateSafety()
    {
        if (string.IsNullOrWhiteSpace(Destination) || state.Source is not { } source)
        {
            SafetyText = "Bitte wähle zuerst einen Zielordner und stelle sicher, dass die ursprüngliche Scanquelle ausgewählt ist.";
            safetyReport = null;
            return null;
        }

        var sourceDisks = source.Disk is { } disk
            ? new[] { disk.Index }
            : source.ImagePath is { } imagePath
                ? services.Topology.DiskIndicesOfPath(imagePath)
                : Array.Empty<int>();
        var report = services.Safety.EvaluateDestination(
            Destination,
            sourceDisks,
            source.ImagePath,
            state.SelectedEntries.Sum(entry => entry.Size) + state.SelectedCarvedFiles.Sum(file => file.Length));

        SafetyText = report.Findings.Count == 0
            ? "Zielprüfung erfolgreich: keine Sicherheitswarnungen."
            : string.Join(Environment.NewLine, report.Findings.Select(finding => $"{finding.Severity}: {finding.Message}"));

        safetyReport = report;
        return report;
    }

    private void RefreshSafety()
    {
        EvaluateSafety();
        ((RelayCommand)StartCommand).RaiseCanExecuteChanged();
    }

    private bool CanStart()
    {
        if (IsRunning || SelectedCount == 0 || string.IsNullOrWhiteSpace(Destination) || state.Source?.Key != state.ResultsSourceKey)
            return false;
        var report = safetyReport;
        return report is not null && !report.IsBlocked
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
        cancellation = new CancellationTokenSource();
        var token = cancellation.Token;
        Progress = 0;
        ResultText = string.Empty;
        Status = "Wiederherstellung läuft …";
        try
        {
            using var block = await source.OpenAsync(token);
            var acknowledged = report.Findings.Where(finding => finding.RequiresAcknowledgement)
                .Select(finding => finding.Code).ToHashSet(StringComparer.Ordinal);
            var options = new RecoveryOptions(
                Destination,
                PreserveStructure: true,
                ComputeHash: true,
                SkipDuplicates: true,
                IncludePartiallyDamaged,
                source.Disk is { } physical ? new[] { physical.Index } : source.ImagePath is { } path ? services.Topology.DiskIndicesOfPath(path) : Array.Empty<int>(),
                source.ImagePath,
                acknowledged);
            var items = state.SelectedEntries
                .Select(entry => new RecoveryItem(entry, RicoRecovery.Core.Evaluation.RecoverabilityEvaluator.Evaluate(entry)))
                .ToList();
            var progress = new Progress<ScanProgress>(value => Progress = Math.Clamp(value.Fraction * 100, 0, 100));
            var writer = new RecoveryWriter(services.Safety);
            var fileReport = items.Count == 0
                ? new RecoveryReport(Array.Empty<RecoveryFileResult>(), 0, 0, 0, 0)
                : await writer.RecoverAsync(block, items, options, progress, token);
            var carvedReport = state.SelectedCarvedFiles.Count == 0
                ? new RecoveryReport(Array.Empty<RecoveryFileResult>(), 0, 0, 0, 0)
                : await writer.RecoverCarvedAsync(block, state.SelectedCarvedFiles, options, token);
            var recovery = new RecoveryReport(
                fileReport.Files.Concat(carvedReport.Files).ToList(),
                fileReport.BytesWritten + carvedReport.BytesWritten,
                fileReport.Recovered + carvedReport.Recovered,
                fileReport.Failed + carvedReport.Failed,
                fileReport.Skipped + carvedReport.Skipped);
            await services.Runner.RecordRecoveryAsync(sessionId, recovery, token);
            ResultText = $"{recovery.Recovered:N0} wiederhergestellt · {recovery.Failed:N0} fehlgeschlagen · {recovery.Skipped:N0} übersprungen · {recovery.BytesWritten:N0} Bytes geschrieben.";
            Status = recovery.Failed == 0 ? "Wiederherstellung abgeschlossen." : "Wiederherstellung mit Fehlern abgeschlossen.";
            Progress = 100;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or OperationCanceledException)
        {
            Status = "Wiederherstellung abgebrochen: " + exception.Message;
        }
        finally
        {
            cancellation?.Dispose();
            cancellation = null;
            IsRunning = false;
        }
    }
}
