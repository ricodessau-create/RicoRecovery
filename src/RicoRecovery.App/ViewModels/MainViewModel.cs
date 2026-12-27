using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Reflection;
using RicoRecovery.App.Mvvm;
using RicoRecovery.App.Services;
using RicoRecovery.Core.Formatting;

namespace RicoRecovery.App.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private readonly AppServices services;
    private readonly AppState state;
    private readonly Dictionary<PageId, PageViewModel> pages = [];
    private readonly NavigationItemViewModel methodsItem;
    private readonly NavigationItemViewModel progressItem;
    private readonly NavigationItemViewModel foundFilesItem;
    private readonly NavigationItemViewModel previewItem;
    private readonly NavigationItemViewModel recoveryItem;
    private readonly bool isAdministrator;
    private PageViewModel currentPage;
    private bool suppress;

    public MainViewModel(AppServices services, AppState state)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(state);

        this.services = services;
        this.state = state;
        isAdministrator = services.Topology.IsAdministrator;

        methodsItem = new NavigationItemViewModel(PageId.ScanMethods, "Scanverfahren", "\uE721", false, "Wähle zuerst einen Datenträger.", "2");
        progressItem = new NavigationItemViewModel(PageId.ScanProgress, "Scanfortschritt", "\uE916", false, "Es wurde noch kein Scan gestartet.", "3");
        foundFilesItem = new NavigationItemViewModel(PageId.FoundFiles, "Gefundene Dateien", "\uE8A5", false, "Nach einem Scan verfügbar.", "4");
        previewItem = new NavigationItemViewModel(PageId.Preview, "Dateivorschau", "\uE7B3", false, "Wähle zuerst eine Datei aus.");
        recoveryItem = new NavigationItemViewModel(PageId.Recovery, "Wiederherstellung", "\uE8B7", false, "Wähle wiederherstellbare Dateien aus.", "5");

        NavigationItems =
        [
            new NavigationItemViewModel(PageId.Home, "Startseite", "\uE80F", true),
            new NavigationItemViewModel(PageId.DiskSelection, "Datenträger", "\uEDA2", true, step: "1"),
            methodsItem,
            progressItem,
            foundFilesItem,
            previewItem,
            recoveryItem
        ];

        ToolItems =
        [
            new NavigationItemViewModel(PageId.Images, "Abbilder", "\uE7F1", true),
            new NavigationItemViewModel(PageId.Logs, "Protokolle", "\uE9D9", true)
        ];

        SettingsItems =
        [
            new NavigationItemViewModel(PageId.Settings, "Einstellungen", "\uE713", true)
        ];

        foreach (var item in AllItems())
        {
            item.PropertyChanged += OnItemChanged;
        }

        state.NavigationRequested += NavigateTo;
        state.PropertyChanged += OnStateChanged;

        currentPage = GetPage(PageId.Home)!;
        NavigateTo(PageId.Home);
        UpdateAvailability();
    }

    public ObservableCollection<NavigationItemViewModel> NavigationItems { get; }

    public ObservableCollection<NavigationItemViewModel> SettingsItems { get; }

    public ObservableCollection<NavigationItemViewModel> ToolItems { get; }

    public PageViewModel CurrentPage
    {
        get => currentPage;
        private set => SetProperty(ref currentPage, value);
    }

    public bool IsBusy => state.IsBusy;

    public string VersionText =>
        $"Version {Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0"}";

    public string SourceText => state.Source is null
        ? "Keine Quelle gewählt"
        : $"Quelle: {state.Source.DisplayName} ({SizeFormatter.Format(state.Source.Length)})";

    public string ActionText => state.StatusText;

    public string AdminText => isAdministrator ? "Administratorrechte: aktiv" : "Administratorrechte: nicht aktiv";

    private IEnumerable<NavigationItemViewModel> AllItems() => NavigationItems.Concat(ToolItems).Concat(SettingsItems);

    private void NavigateTo(PageId page)
    {
        var target = GetPage(page);

        if (target is null)
        {
            return;
        }

        suppress = true;

        foreach (var item in AllItems())
        {
            item.IsSelected = item.Page == page;
        }

        suppress = false;

        CurrentPage = target;
        target.OnNavigatedTo();
    }

    private PageViewModel? GetPage(PageId page)
    {
        if (pages.TryGetValue(page, out var existing))
        {
            return existing;
        }

        PageViewModel? created = page switch
        {
            PageId.Home => new HomeViewModel(services, state),
            PageId.DiskSelection => new DiskSelectionViewModel(services, state),
            PageId.ScanMethods => new ScanMethodViewModel(services, state),
            PageId.ScanProgress => new ScanProgressViewModel(services, state),
            PageId.FoundFiles => new FoundFilesViewModel(services, state),
            PageId.Preview => new PreviewViewModel(state),
            PageId.Recovery => new RecoveryViewModel(services, state),
            PageId.Images => new ImagesViewModel(services, state),
            PageId.Logs => new LogsViewModel(services, state),
            PageId.Settings => new SettingsViewModel(services),
            _ => null
        };

        if (created is not null)
        {
            pages[page] = created;
        }

        return created;
    }

    private void OnItemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (suppress || e.PropertyName != nameof(NavigationItemViewModel.IsSelected) || sender is not NavigationItemViewModel item)
        {
            return;
        }

        if (item.IsSelected)
        {
            NavigateTo(item.Page);
        }
    }

    private void OnStateChanged(object? sender, PropertyChangedEventArgs e)
    {
        UpdateAvailability();
        OnPropertyChanged(nameof(SourceText));
        OnPropertyChanged(nameof(ActionText));
    }

    private void UpdateAvailability()
    {
        methodsItem.IsEnabled = state.Source is not null;
        progressItem.IsEnabled = state.LastSessionId is not null || state.IsScanRunning;
        progressItem.Badge = state.ProgressBadge;
        foundFilesItem.IsEnabled = state.LastSessionId is not null;
        previewItem.IsEnabled = state.SelectedEntry is not null && state.Source?.Key == state.ResultsSourceKey;
        recoveryItem.IsEnabled = state.SelectedEntries.Count + state.SelectedCarvedFiles.Count > 0 && state.Source?.Key == state.ResultsSourceKey;
    }
}
