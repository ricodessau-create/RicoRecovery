using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using RicoRecovery.App.Mvvm;
using RicoRecovery.App.Services;
using RicoRecovery.Core.Models;
using RicoRecovery.Recovery.Sessions;

namespace RicoRecovery.App.ViewModels;

public sealed class LogSessionItemViewModel
{
    public LogSessionItemViewModel(ScanSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        Session = session;
        Display = new RecentSessionViewModel(session);
    }

    public ScanSession Session { get; }

    public RecentSessionViewModel Display { get; }

    public string Title => Display.Title;

    public string CountText => Display.CountText;

    public string StatusText => Display.StatusText;

    public string StatusKind => Display.StatusKind;
}

public sealed class LogsViewModel : PageViewModel
{
    private const int MaximumDisplayedLines = 2000;

    private readonly AppServices services;
    private readonly AppState state;
    private LogSessionItemViewModel? selectedSession;
    private int filterIndex;
    private string? errorText;
    private string? infoText;
    private string lineSummary = string.Empty;
    private int loadVersion;

    public LogsViewModel(AppServices services, AppState state)
        : base(
            "Protokolle",
            "Alle Sitzungen mit ihrem Verlauf. Hier kannst du Protokolle prüfen, exportieren, Ergebnisse erneut öffnen und alte Sitzungen löschen.")
    {
        this.services = services;
        this.state = state;

        RefreshCommand = new RelayCommand(Refresh);
        ExportCommand = new AsyncRelayCommand(() => ExportAsync("Text"), () => selectedSession is not null);
        ExportJsonCommand = new AsyncRelayCommand(() => ExportAsync("Json"), () => selectedSession is not null);
        ExportCsvCommand = new AsyncRelayCommand(() => ExportAsync("Csv"), () => selectedSession is not null);
        DeleteCommand = new RelayCommand(Delete, () => selectedSession is not null && !IsRunning(selectedSession));
        OpenResultsCommand = new RelayCommand(OpenResults, () => selectedSession is { Session.Status: SessionStatus.Completed or SessionStatus.Cancelled });
    }

    public ObservableCollection<LogSessionItemViewModel> Sessions { get; } = [];

    public ObservableCollection<LogLineViewModel> Lines { get; } = [];

    public ICommand RefreshCommand { get; }

    public ICommand ExportCommand { get; }

    public ICommand ExportJsonCommand { get; }

    public ICommand ExportCsvCommand { get; }

    public ICommand DeleteCommand { get; }

    public ICommand OpenResultsCommand { get; }

    public bool HasSessions => Sessions.Count > 0;

    public bool NoSessions => Sessions.Count == 0;

    public bool HasSelection => selectedSession is not null;

    public LogSessionItemViewModel? SelectedSession
    {
        get => selectedSession;
        set
        {
            if (SetProperty(ref selectedSession, value))
            {
                OnPropertyChanged(nameof(HasSelection));
                CommandManager.InvalidateRequerySuggested();
                _ = LoadLinesAsync();
            }
        }
    }

    public bool FilterAll
    {
        get => filterIndex == 0;
        set => SetFilter(0, value);
    }

    public bool FilterWarnings
    {
        get => filterIndex == 1;
        set => SetFilter(1, value);
    }

    public bool FilterErrors
    {
        get => filterIndex == 2;
        set => SetFilter(2, value);
    }

    public string? ErrorText
    {
        get => errorText;
        private set => SetProperty(ref errorText, value);
    }

    public string? InfoText
    {
        get => infoText;
        private set => SetProperty(ref infoText, value);
    }

    public string LineSummary
    {
        get => lineSummary;
        private set => SetProperty(ref lineSummary, value);
    }

    public override void OnNavigatedTo() => Refresh();

    private void SetFilter(int index, bool selected)
    {
        if (!selected || filterIndex == index)
        {
            return;
        }

        filterIndex = index;
        OnPropertyChanged(nameof(FilterAll));
        OnPropertyChanged(nameof(FilterWarnings));
        OnPropertyChanged(nameof(FilterErrors));
        _ = LoadLinesAsync();
    }

    private string? MinimumLevel => filterIndex switch
    {
        1 => LogLevels.Warning,
        2 => LogLevels.Error,
        _ => null
    };

    private bool IsRunning(LogSessionItemViewModel item) =>
        item.Session.Status == SessionStatus.Running && state.IsScanRunning;

    private void Refresh()
    {
        ErrorText = null;
        InfoText = null;

        var previous = selectedSession?.Session.Id;

        try
        {
            var sessions = services.Sessions.List();

            Sessions.Clear();

            foreach (var session in sessions.OrderByDescending(candidate => candidate.Created))
            {
                Sessions.Add(new LogSessionItemViewModel(session));
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ErrorText = "Die Sitzungen konnten nicht gelesen werden: " + exception.Message;
        }

        OnPropertyChanged(nameof(HasSessions));
        OnPropertyChanged(nameof(NoSessions));

        SelectedSession = Sessions.FirstOrDefault(item => item.Session.Id == previous) ?? Sessions.FirstOrDefault();
    }

    private async Task LoadLinesAsync()
    {
        var version = ++loadVersion;
        var item = selectedSession;

        Lines.Clear();
        LineSummary = string.Empty;

        if (item is null)
        {
            return;
        }

        try
        {
            var entries = await services.Sessions.ReadLogAsync(item.Session.Id, MinimumLevel).ConfigureAwait(true);

            if (version != loadVersion)
            {
                return;
            }

            var shown = entries.Count > MaximumDisplayedLines ? entries.Skip(entries.Count - MaximumDisplayedLines) : entries;

            foreach (var entry in shown)
            {
                Lines.Add(new LogLineViewModel($"{entry.Timestamp:HH:mm:ss}  {entry.Level,-8}  {entry.Message}", entry.Level));
            }

            LineSummary = entries.Count == 0
                ? "Keine Meldungen für diese Auswahl."
                : entries.Count > MaximumDisplayedLines
                    ? $"Die letzten {MaximumDisplayedLines:N0} von {entries.Count:N0} Meldungen. Der Export enthält alle."
                    : $"{entries.Count:N0} Meldungen";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            if (version == loadVersion)
            {
                ErrorText = "Das Protokoll konnte nicht gelesen werden: " + exception.Message;
            }
        }
    }

    private async Task ExportAsync(string kind)
    {
        if (selectedSession is null)
        {
            return;
        }

        var (format, extension, filter) = kind switch
        {
            "Json" => (SessionExportFormat.Json, ".json", "JSON-Datei (*.json)|*.json"),
            "Csv" => (SessionExportFormat.Csv, ".csv", "CSV-Datei (*.csv)|*.csv"),
            _ => (SessionExportFormat.Text, ".txt", "Textdatei (*.txt)|*.txt")
        };

        var session = selectedSession.Session;

        var dialog = new SaveFileDialog
        {
            Title = "Protokoll exportieren",
            Filter = filter,
            DefaultExt = extension,
            AddExtension = true,
            OverwritePrompt = true,
            FileName = $"DataRescue-Protokoll-{session.Created:yyyyMMdd-HHmm}{extension}"
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        ErrorText = null;
        InfoText = null;

        try
        {
            await SessionExporter.ExportAsync(services.Sessions, session.Id, dialog.FileName, format, MinimumLevel).ConfigureAwait(true);
            InfoText = "Exportiert nach " + dialog.FileName;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            ErrorText = "Der Export ist fehlgeschlagen: " + exception.Message;
        }
    }

    private void Delete()
    {
        if (selectedSession is null)
        {
            return;
        }

        var session = selectedSession.Session;

        var answer = MessageBox.Show(
            $"Die Sitzung „{selectedSession.Title}“ mit allen Ergebnissen und dem Protokoll wird gelöscht. Deine Quelldaten und bereits wiederhergestellte Dateien bleiben unberührt.\n\nFortfahren?",
            "Sitzung löschen",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            services.Sessions.Delete(session.Id);

            if (state.LastSessionId == session.Id)
            {
                state.LastSessionId = null;
                state.ResultsSourceKey = null;
            }

            Refresh();
            InfoText = "Die Sitzung wurde gelöscht.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ErrorText = "Die Sitzung konnte nicht gelöscht werden: " + exception.Message;
        }
    }

    private void OpenResults()
    {
        if (selectedSession is null)
        {
            return;
        }

        state.LastSessionId = selectedSession.Session.Id;
        state.Navigate(PageId.FoundFiles);
    }
}
