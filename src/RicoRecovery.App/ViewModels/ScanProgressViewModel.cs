using System.IO;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Windows.Input;
using System.Windows.Threading;
using RicoRecovery.App.Mvvm;
using RicoRecovery.App.Services;
using RicoRecovery.Core.Abstractions;
using RicoRecovery.Core.Formatting;
using RicoRecovery.Core.Models;

namespace RicoRecovery.App.ViewModels;

public sealed class ScanProgressViewModel : PageViewModel
{
    private const int LogTailLines = 14;

    private readonly AppServices services;
    private readonly AppState state;
    private readonly DispatcherTimer timer;
    private readonly Stopwatch stopwatch = new();
    private HashSet<string> knownDirectories = [];
    private CancellationTokenSource? cancellation;
    private ScanSession? lastSession;
    private Guid? sessionId;
    private bool refreshing;
    private bool hasBaseline;
    private long baselineBytes;
    private double baselineSeconds;

    private bool isRunning;
    private string statusLabel = "Bereit";
    private string statusKind = "Neutral";
    private double percent;
    private string percentText = "0 %";
    private string processedText = string.Empty;
    private string elapsedText = "00:00:00";
    private string remainingText = "–";
    private string speedText = "–";
    private string positionText = "–";
    private string filesFoundText = "0";
    private string deletedText = "–";
    private string badSectorsText = "–";
    private string errorsText = "0";
    private string? errorText;
    private bool canResume;

    public ScanProgressViewModel(AppServices services, AppState state)
        : base("Scanfortschritt", "Es wurde noch kein Scan gestartet.")
    {
        this.services = services;
        this.state = state;

        timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += async (_, _) => await TickAsync().ConfigureAwait(true);

        CancelCommand = new RelayCommand(() => cancellation?.Cancel(), () => isRunning);
        ResumeCommand = new RelayCommand(() => _ = ResumeLastAsync(), () => canResume && !isRunning && !state.IsBusy);
        NewScanCommand = new RelayCommand(() => state.Navigate(PageId.DiskSelection), () => !isRunning);
    }

    public ObservableCollection<LogLineViewModel> Log { get; } = [];

    public ICommand CancelCommand { get; }

    public ICommand ResumeCommand { get; }

    public ICommand NewScanCommand { get; }

    public bool IsRunning
    {
        get => isRunning;
        private set => SetProperty(ref isRunning, value);
    }

    public string StatusLabel
    {
        get => statusLabel;
        private set => SetProperty(ref statusLabel, value);
    }

    public string StatusKind
    {
        get => statusKind;
        private set => SetProperty(ref statusKind, value);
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

    public string ProcessedText
    {
        get => processedText;
        private set => SetProperty(ref processedText, value);
    }

    public string ElapsedText
    {
        get => elapsedText;
        private set => SetProperty(ref elapsedText, value);
    }

    public string RemainingText
    {
        get => remainingText;
        private set => SetProperty(ref remainingText, value);
    }

    public string SpeedText
    {
        get => speedText;
        private set => SetProperty(ref speedText, value);
    }

    public string PositionText
    {
        get => positionText;
        private set => SetProperty(ref positionText, value);
    }

    public string FilesFoundText
    {
        get => filesFoundText;
        private set => SetProperty(ref filesFoundText, value);
    }

    public string DeletedText
    {
        get => deletedText;
        private set => SetProperty(ref deletedText, value);
    }

    public string BadSectorsText
    {
        get => badSectorsText;
        private set => SetProperty(ref badSectorsText, value);
    }

    public string ErrorsText
    {
        get => errorsText;
        private set => SetProperty(ref errorsText, value);
    }

    public string? ErrorText
    {
        get => errorText;
        private set
        {
            if (SetProperty(ref errorText, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    public bool HasError => !string.IsNullOrEmpty(errorText);

    public bool CanResume
    {
        get => canResume;
        private set => SetProperty(ref canResume, value);
    }

    public override void OnNavigatedTo()
    {
        if (isRunning)
        {
            return;
        }

        if (state.PendingScan is { } request)
        {
            state.PendingScan = null;
            _ = RunScanAsync(request);
        }
        else if (state.PendingResume is { } id && state.Source is { } source)
        {
            state.PendingResume = null;
            _ = ResumeSessionAsync(id, source);
        }
    }

    private Task RunScanAsync(ScanRequest request)
    {
        var runner = services.Runner;
        var key = request.Source.Key;

        Func<IBlockSource, IProgress<ScanProgress>, CancellationToken, Task<ScanSession>> operation;
        string title;

        if (request.Method == ScanMethod.QuickScan)
        {
            title = "Schnellscan läuft";
            operation = (block, progress, token) => runner.RunQuickScanAsync(block, key, progress, token);
        }
        else if (request.Method == ScanMethod.DeepScan)
        {
            title = "Tiefenscan läuft";
            operation = (block, progress, token) => runner.RunDeepScanAsync(block, key, request.Options, progress, token);
        }
        else
        {
            title = "Partitionsanalyse läuft";
            operation = (block, progress, token) => runner.RunPartitionAnalysisAsync(block, key, progress, token);
        }

        return ExecuteAsync(request.Source, title, null, operation);
    }

    private Task ResumeLastAsync() =>
        lastSession is null || state.Source is null
            ? Task.CompletedTask
            : ResumeSessionAsync(lastSession.Id, state.Source);

    private Task ResumeSessionAsync(Guid id, ScanSource source) =>
        ExecuteAsync(
            source,
            "Tiefenscan wird fortgesetzt",
            id,
            (block, progress, token) => services.Runner.ResumeAsync(id, block, source.Key, progress, token));

    private async Task ExecuteAsync(
        ScanSource source,
        string title,
        Guid? existingSession,
        Func<IBlockSource, IProgress<ScanProgress>, CancellationToken, Task<ScanSession>> operation)
    {
        Reset(source, title, existingSession);

        var progress = new Progress<ScanProgress>(OnProgress);
        ScanSession? result = null;
        IBlockSource? block = null;

        cancellation = new CancellationTokenSource();

        try
        {
            block = await source.OpenAsync(cancellation.Token).ConfigureAwait(true);
            var reader = block;
            var token = cancellation.Token;
            result = await Task.Run(() => operation(reader, progress, token), CancellationToken.None).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            ErrorText = "Der Scan wurde vor dem Start abgebrochen.";
        }
        catch (IOException exception)
        {
            ErrorText = "Der Datenträger konnte nicht gelesen werden: " + exception.Message;
        }
        catch (Exception exception)
        {
            ErrorText = exception.Message;
        }
        finally
        {
            block?.Dispose();
            timer.Stop();
            stopwatch.Stop();
            cancellation.Dispose();
            cancellation = null;
            IsRunning = false;
            state.IsScanRunning = false;
        }

        if (result is not null)
        {
            await FinishAsync(result).ConfigureAwait(true);
        }
        else
        {
            StatusLabel = "Fehlgeschlagen";
            StatusKind = "Danger";
            Title = "Scan nicht gestartet";
            Subtitle = source.DisplayName;
            state.StatusText = "Scan nicht gestartet";
            state.ProgressBadge = string.Empty;
        }
    }

    private void Reset(ScanSource source, string title, Guid? existingSession)
    {
        knownDirectories = Directory.Exists(services.Sessions.RootDirectory)
            ? Directory.EnumerateDirectories(services.Sessions.RootDirectory).ToHashSet(StringComparer.OrdinalIgnoreCase)
            : [];

        sessionId = existingSession;
        lastSession = null;
        hasBaseline = false;
        Log.Clear();
        state.SelectedEntry = null;
        state.SelectedEntries = Array.Empty<FileSystemEntry>();
        state.SelectedCarvedFiles = Array.Empty<StoredCarvedFile>();
        ErrorText = null;
        CanResume = false;
        Percent = 0;
        PercentText = "0 %";
        ProcessedText = string.Empty;
        ElapsedText = "00:00:00";
        RemainingText = "–";
        SpeedText = "–";
        PositionText = "–";
        FilesFoundText = "0";
        DeletedText = "–";
        BadSectorsText = "–";
        ErrorsText = "0";
        StatusLabel = "Läuft";
        StatusKind = "Info";
        Title = title;
        Subtitle = $"{source.DisplayName} · {SizeFormatter.Format(source.Length)}";
        IsRunning = true;

        state.IsScanRunning = true;
        state.StatusText = title;
        state.ProgressBadge = "0 %";

        stopwatch.Restart();
        timer.Start();
    }

    private void OnProgress(ScanProgress report)
    {
        Percent = report.Fraction * 100;
        PercentText = $"{Percent:0} %";
        ProcessedText = $"{SizeFormatter.Format(report.BytesProcessed)} von {SizeFormatter.Format(report.TotalBytes)} untersucht";
        PositionText = $"{report.BytesProcessed:N0} Bytes";
        FilesFoundText = report.FilesFound.ToString("N0");

        var seconds = stopwatch.Elapsed.TotalSeconds;

        if (!hasBaseline)
        {
            hasBaseline = true;
            baselineBytes = report.BytesProcessed;
            baselineSeconds = seconds;
        }
        else if (seconds - baselineSeconds > 1 && report.BytesProcessed > baselineBytes)
        {
            var rate = (report.BytesProcessed - baselineBytes) / (seconds - baselineSeconds);
            SpeedText = $"{SizeFormatter.Format((long)rate)}/s";
            RemainingText = "ca. " + FormatDuration(TimeSpan.FromSeconds((report.TotalBytes - report.BytesProcessed) / rate));
        }

        state.ProgressBadge = PercentText;
        state.StatusText = $"{Title} – {PercentText}";
    }

    private async Task TickAsync()
    {
        ElapsedText = FormatDuration(stopwatch.Elapsed);

        if (refreshing)
        {
            return;
        }

        refreshing = true;

        try
        {
            if (sessionId is null)
            {
                DiscoverSession();
            }

            if (sessionId is { } id)
            {
                await ReloadLogAsync(id).ConfigureAwait(true);
            }
        }
        finally
        {
            refreshing = false;
        }
    }

    private void DiscoverSession()
    {
        if (!Directory.Exists(services.Sessions.RootDirectory))
        {
            return;
        }

        foreach (var directory in Directory.EnumerateDirectories(services.Sessions.RootDirectory))
        {
            if (knownDirectories.Contains(directory) || !Guid.TryParseExact(Path.GetFileName(directory), "N", out var id))
            {
                continue;
            }

            sessionId = id;
            state.LastSessionId = id;

            return;
        }
    }

    private async Task FinishAsync(ScanSession session)
    {
        sessionId = session.Id;
        lastSession = session;
        state.LastSessionId = session.Id;

        Percent = session.Status == SessionStatus.Completed ? 100 : session.Progress * 100;
        PercentText = $"{Percent:0} %";
        FilesFoundText = session.FilesFound.ToString("N0");
        DeletedText = session.Method == ScanMethod.QuickScan ? session.DeletedFound.ToString("N0") : "–";
        BadSectorsText = session.BadSectors.ToString("N0");
        ErrorsText = session.ErrorCount.ToString("N0");
        ElapsedText = FormatDuration(stopwatch.Elapsed);
        RemainingText = "–";
        CanResume = session.CanResume;
        Subtitle = session.Summary ?? Subtitle;

        (Title, StatusLabel, StatusKind) = session.Status switch
        {
            SessionStatus.Completed => ("Scan abgeschlossen", "Abgeschlossen", "Success"),
            SessionStatus.Cancelled => ("Scan abgebrochen", session.CanResume ? "Fortsetzbar" : "Abgebrochen", "Warning"),
            _ => ("Scan fehlgeschlagen", "Fehlgeschlagen", "Danger")
        };

        state.StatusText = Title;
        state.ProgressBadge = session.Status == SessionStatus.Completed ? string.Empty : PercentText;

        await ReloadLogAsync(session.Id).ConfigureAwait(true);
    }

    private async Task ReloadLogAsync(Guid id)
    {
        var path = services.Sessions.LogPath(id);

        if (!File.Exists(path))
        {
            return;
        }

        try
        {
            var lines = new Queue<string>();

            await using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096, true))
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                while (await reader.ReadLineAsync().ConfigureAwait(true) is { } line)
                {
                    if (line.Length == 0)
                    {
                        continue;
                    }

                    lines.Enqueue(line);

                    if (lines.Count > LogTailLines)
                    {
                        lines.Dequeue();
                    }
                }
            }

            Log.Clear();

            foreach (var line in lines)
            {
                ScanLogEntry? entry;

                try
                {
                    entry = JsonSerializer.Deserialize<ScanLogEntry>(line);
                }
                catch (JsonException)
                {
                    continue;
                }

                if (entry is not null)
                {
                    Log.Add(new LogLineViewModel($"{entry.Timestamp:HH:mm:ss}  {entry.Level,-8} {entry.Message}", entry.Level));
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static string FormatDuration(TimeSpan duration) =>
        $"{(int)duration.TotalHours:00}:{duration.Minutes:00}:{duration.Seconds:00}";
}
