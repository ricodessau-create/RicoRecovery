using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using RicoRecovery.App.Mvvm;
using RicoRecovery.App.Services;
using RicoRecovery.Core.Formatting;
using RicoRecovery.Core.Models;
using RicoRecovery.Core.Safety;
using RicoRecovery.Recovery.Imaging;

namespace RicoRecovery.App.ViewModels;

public sealed class ImagesViewModel : PageViewModel
{
    private readonly AppServices services;
    private readonly AppState state;
    private CancellationTokenSource? cancellation;
    private string destinationPath = string.Empty;
    private string? lastImagePath;
    private int lastBadRangeCount;
    private bool isRunning;
    private bool isIndeterminate;
    private double percent;
    private string percentText = "0 %";
    private string phaseText = "Bereit";
    private string detailText = string.Empty;
    private string? errorText;
    private string? resultText;
    private bool resultHasWarning;
    private long baselineBytes = -1;
    private Stopwatch stopwatch = new();

    public ImagesViewModel(AppServices services, AppState state)
        : base(
            "Abbilder",
            "Sichere einen Datenträger vollständig in eine Abbilddatei und arbeite danach nur noch mit der Kopie. Das schont beschädigte Datenträger.")
    {
        this.services = services;
        this.state = state;

        ChooseDestinationCommand = new RelayCommand(ChooseDestination, () => !isRunning);
        StartCommand = new AsyncRelayCommand(StartAsync, CanStart);
        CancelCommand = new RelayCommand(() => cancellation?.Cancel(), () => isRunning);
        RetryBadRangesCommand = new AsyncRelayCommand(RetryBadRangesAsync, () => !isRunning && lastImagePath is not null && lastBadRangeCount > 0 && state.Source?.Disk is not null);
        OpenAsSourceCommand = new RelayCommand(OpenAsSource, () => !isRunning && lastImagePath is not null && File.Exists(lastImagePath));
        OpenImageFileCommand = new RelayCommand(OpenImageFile, () => !isRunning);
        state.PropertyChanged += OnStateChanged;
    }

    public ICommand ChooseDestinationCommand { get; }

    public ICommand StartCommand { get; }

    public ICommand CancelCommand { get; }

    public ICommand RetryBadRangesCommand { get; }

    public ICommand OpenAsSourceCommand { get; }

    public ICommand OpenImageFileCommand { get; }

    public string SourceText => state.Source switch
    {
        null => "Es ist noch kein Datenträger ausgewählt. Wähle zuerst auf der Seite „Datenträgerauswahl“ einen Datenträger.",
        { Disk: null } source => $"{source.DisplayName} ist bereits eine Abbilddatei. Ein Abbild kann nur von einem physischen Datenträger erstellt werden.",
        var source => $"{source.DisplayName} · {SizeFormatter.Format(source.Length)}"
    };

    public bool HasDiskSource => state.Source?.Disk is not null;

    public bool NeedsAdministrator => HasDiskSource && !services.Topology.IsAdministrator;

    public string OptionsText
    {
        get
        {
            var settings = services.Settings;
            var hash = settings.ImageComputeHash ? "SHA-256-Prüfsumme" : "keine Prüfsumme";
            var verify = settings.ImageVerifyAfterCreate ? "Vergleich mit der Quelle nach dem Kopieren" : "kein Vergleich nach dem Kopieren";

            return $"Blockgröße {settings.ImageBlockSizeMiB} MiB · {settings.ImageMaxRetries} Wiederholungen je Lesefehler · {hash} · {verify}. Änderbar unter Einstellungen.";
        }
    }

    public string DestinationPath
    {
        get => destinationPath;
        private set
        {
            if (SetProperty(ref destinationPath, value))
            {
                OnPropertyChanged(nameof(HasDestination));
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public bool HasDestination => destinationPath.Length > 0;

    public bool IsRunning
    {
        get => isRunning;
        private set
        {
            if (SetProperty(ref isRunning, value))
            {
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public bool IsIndeterminate
    {
        get => isIndeterminate;
        private set => SetProperty(ref isIndeterminate, value);
    }

    public double Percent
    {
        get => percent;
        private set => SetProperty(ref percent, value);
    }

    public string PercentText
    {
        get => percentText;
        private set => SetProperty(ref percentText, value);
    }

    public string PhaseText
    {
        get => phaseText;
        private set => SetProperty(ref phaseText, value);
    }

    public string DetailText
    {
        get => detailText;
        private set => SetProperty(ref detailText, value);
    }

    public string? ErrorText
    {
        get => errorText;
        private set => SetProperty(ref errorText, value);
    }

    public string? ResultText
    {
        get => resultText;
        private set
        {
            if (SetProperty(ref resultText, value))
            {
                OnPropertyChanged(nameof(ResultIsSuccess));
            }
        }
    }

    public bool ResultHasWarning
    {
        get => resultHasWarning;
        private set
        {
            if (SetProperty(ref resultHasWarning, value))
            {
                OnPropertyChanged(nameof(ResultIsSuccess));
            }
        }
    }

    public bool ResultIsSuccess => resultText is not null && !resultHasWarning;

    public override void OnNavigatedTo()
    {
        RaiseSourceChanged();
        OnPropertyChanged(nameof(OptionsText));
    }

    private void OnStateChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppState.Source))
        {
            RaiseSourceChanged();
        }
    }

    private void RaiseSourceChanged()
    {
        OnPropertyChanged(nameof(SourceText));
        OnPropertyChanged(nameof(HasDiskSource));
        OnPropertyChanged(nameof(NeedsAdministrator));
        CommandManager.InvalidateRequerySuggested();
    }

    private bool CanStart() =>
        !isRunning && HasDestination && state.Source?.Disk is not null && services.Topology.IsAdministrator;

    private ImageCreationOptions BuildOptions()
    {
        var settings = services.Settings;

        return new ImageCreationOptions(
            settings.ImageBlockSizeMiB * 1024 * 1024,
            settings.ImageMaxRetries,
            100,
            128,
            16,
            true,
            settings.ImageComputeHash);
    }

    private void ChooseDestination()
    {
        var model = state.Source?.Disk?.Model;
        var safeName = string.IsNullOrWhiteSpace(model) ? "Datentraeger" : model;

        foreach (var invalid in Path.GetInvalidFileNameChars())
        {
            safeName = safeName.Replace(invalid, '-');
        }

        var dialog = new SaveFileDialog
        {
            Title = "Speicherort für das Abbild wählen",
            Filter = "Raw-Abbild (*.img)|*.img",
            DefaultExt = ".img",
            AddExtension = true,
            OverwritePrompt = false,
            FileName = safeName + ".img"
        };

        if (dialog.ShowDialog() == true)
        {
            DestinationPath = dialog.FileName;
            ErrorText = null;
        }
    }

    private async Task StartAsync()
    {
        if (state.Source is not { Disk: { } disk } sourceInfo)
        {
            ErrorText = "Wähle zuerst einen physischen Datenträger aus.";

            return;
        }

        var target = Path.GetFullPath(destinationPath);
        var directory = Path.GetDirectoryName(target)!;

        var report = services.Safety.EvaluateDestination(directory, [disk.Index], null, disk.SizeBytes);

        if (!report.CanProceed(new HashSet<string>(StringComparer.OrdinalIgnoreCase)))
        {
            ErrorText = string.Join(" ", report.Findings
                .Where(finding => finding.Severity == SafetySeverity.Block
                    || (finding.RequiresAcknowledgement && finding.Severity == SafetySeverity.Warning))
                .Select(finding => finding.Message));

            return;
        }

        var workPath = ImageCreator.WorkingPath(target);
        var previous = await ImageStateStore.LoadAsync(workPath).ConfigureAwait(true);
        var resumable = previous is { Completed: false } && File.Exists(workPath);
        var overwrite = false;

        if (File.Exists(target))
        {
            var answer = MessageBox.Show(
                $"Die Datei existiert bereits und wird ersetzt, sobald das neue Abbild vollständig ist:\n\n{target}\n\nFortfahren?",
                "Abbild erstellen",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (answer != MessageBoxResult.Yes)
            {
                return;
            }

            overwrite = true;
        }

        var confirmation = MessageBox.Show(
            (resumable ? "Die begonnene Abbilderstellung wird fortgesetzt.\n\n" : string.Empty)
            + $"Das Abbild wird zuerst als „{Path.GetFileName(workPath)}“ geschrieben und erst nach dem vollständigen Kopieren umbenannt.\n\nVon {sourceInfo.DisplayName} ({SizeFormatter.Format(disk.SizeBytes)}) wird ein vollständiges Abbild erstellt.\n\nZiel: {target}\n\nDas Ziel muss auf einem anderen physischen Datenträger liegen. Der Quelldatenträger wird ausschließlich gelesen. Fortfahren?",
            "Abbild erstellen",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirmation != MessageBoxResult.Yes)
        {
            return;
        }

        BeginRun("Abbild wird erstellt …");
        lastImagePath = target;
        lastBadRangeCount = previous?.BadRanges.Count ?? 0;
        cancellation = new CancellationTokenSource();
        var token = cancellation.Token;

        try
        {
            using var source = await sourceInfo.OpenAsync(token).ConfigureAwait(true);
            var progress = new Progress<ScanProgress>(OnProgress);
            var result = await new ImageCreator().CreateAsync(source, target, BuildOptions() with { AllowOverwrite = overwrite }, progress, token).ConfigureAwait(true);

            lastBadRangeCount = result.BadRanges.Count;

            var text = $"{SizeFormatter.Format(result.BytesCopied)} kopiert";

            if (result.BytesSkipped > 0)
            {
                text += $", {SizeFormatter.Format(result.BytesSkipped)} nicht lesbar und im Abbild mit Nullen gefüllt ({result.BadRanges.Count} Bereiche)";
            }

            text += ".";

            if (result.Resumed)
            {
                text += " Die Erstellung wurde fortgesetzt.";
            }

            if (result.Sha256 is not null)
            {
                text += $" SHA-256: {result.Sha256}";
            }

            var warning = result.BytesSkipped > 0;

            if (services.Settings.ImageVerifyAfterCreate && result.Completed)
            {
                PhaseText = "Abbild wird mit der Quelle verglichen …";
                IsIndeterminate = true;

                using var image = await ImageOpener.OpenAsync(target, token).ConfigureAwait(true);
                var comparison = await ImageVerifier.CompareAsync(source, image, result.BadRanges, token).ConfigureAwait(true);

                if (comparison.Identical)
                {
                    text += " Vergleich bestanden: Das Abbild stimmt mit der Quelle überein.";
                }
                else
                {
                    warning = true;
                    text += $" Vergleich fehlgeschlagen: erste Abweichung bei Offset {comparison.FirstMismatch:N0}.";
                }
            }

            ResultText = text;
            ResultHasWarning = warning;
            PhaseText = "Abbild fertig";
            state.StatusText = "Abbilderstellung abgeschlossen";
        }
        catch (OperationCanceledException)
        {
            PhaseText = "Abgebrochen";
            ResultText = "Die Abbilderstellung wurde abgebrochen. Der Fortschritt ist gespeichert; mit „Starten“ und demselben Ziel geht es an der Stelle weiter.";
            ResultHasWarning = true;
            state.StatusText = "Abbilderstellung abgebrochen";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception)
        {
            ErrorText = "Die Abbilderstellung ist fehlgeschlagen: " + exception.Message;
            PhaseText = "Fehlgeschlagen";
            state.StatusText = "Abbilderstellung fehlgeschlagen";
        }
        finally
        {
            EndRun();
        }
    }

    private async Task RetryBadRangesAsync()
    {
        if (state.Source is not { Disk: not null } sourceInfo || lastImagePath is null)
        {
            return;
        }

        BeginRun("Fehlerhafte Bereiche werden erneut gelesen …");
        IsIndeterminate = true;
        cancellation = new CancellationTokenSource();
        var token = cancellation.Token;

        try
        {
            using var source = await sourceInfo.OpenAsync(token).ConfigureAwait(true);
            var result = await new ImageCreator().RetryBadRangesAsync(source, lastImagePath, BuildOptions(), token).ConfigureAwait(true);

            lastBadRangeCount = result.BadRanges.Count;
            ResultHasWarning = result.BytesSkipped > 0;
            ResultText = result.BytesSkipped == 0
                ? "Alle zuvor nicht lesbaren Bereiche konnten nun gelesen werden."
                : $"{SizeFormatter.Format(result.BytesSkipped)} sind weiterhin nicht lesbar ({result.BadRanges.Count} Bereiche).";
            PhaseText = "Erneuter Leseversuch beendet";
        }
        catch (OperationCanceledException)
        {
            PhaseText = "Abgebrochen";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception)
        {
            ErrorText = "Der erneute Leseversuch ist fehlgeschlagen: " + exception.Message;
            PhaseText = "Fehlgeschlagen";
        }
        finally
        {
            EndRun();
        }
    }

    private void OpenAsSource()
    {
        if (lastImagePath is null || !File.Exists(lastImagePath))
        {
            return;
        }

        state.Source = ScanSource.FromImage(lastImagePath);
        state.Navigate(PageId.ScanMethods);
    }

    private void OpenImageFile()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Abbilddatei öffnen",
            Filter = "Abbilddateien (*.img;*.dd;*.raw;*.bin;*.iso)|*.img;*.dd;*.raw;*.bin;*.iso|Alle Dateien (*.*)|*.*",
            CheckFileExists = true
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        var source = ScanSource.FromImage(dialog.FileName);

        if (source.Length <= 0)
        {
            ErrorText = "Die Abbilddatei ist leer.";

            return;
        }

        state.Source = source;
        state.Navigate(PageId.ScanMethods);
    }

    private void BeginRun(string phase)
    {
        ErrorText = null;
        ResultText = null;
        ResultHasWarning = false;
        Percent = 0;
        PercentText = "0 %";
        DetailText = string.Empty;
        PhaseText = phase;
        IsIndeterminate = false;
        baselineBytes = -1;
        stopwatch = Stopwatch.StartNew();
        IsRunning = true;
        state.IsScanRunning = true;
        state.StatusText = phase;
    }

    private void EndRun()
    {
        cancellation?.Dispose();
        cancellation = null;
        stopwatch.Stop();
        IsIndeterminate = false;
        IsRunning = false;
        state.IsScanRunning = false;
    }

    private void OnProgress(ScanProgress value)
    {
        if (baselineBytes < 0)
        {
            baselineBytes = value.BytesProcessed;
        }

        Percent = value.Fraction * 100.0;
        PercentText = value.Fraction.ToString("P0", System.Globalization.CultureInfo.CurrentCulture);

        var seconds = stopwatch.Elapsed.TotalSeconds;
        var speed = seconds > 1 ? (value.BytesProcessed - baselineBytes) / seconds : 0;
        var text = $"{SizeFormatter.Format(value.BytesProcessed)} von {SizeFormatter.Format(value.TotalBytes)}";

        if (speed > 0)
        {
            var remaining = TimeSpan.FromSeconds((value.TotalBytes - value.BytesProcessed) / speed);

            text += $" · {SizeFormatter.Format((long)speed)}/s · noch ca. {remaining:hh\\:mm\\:ss}";
        }

        DetailText = text;
        state.StatusText = $"Abbild: {PercentText}";
    }
}
