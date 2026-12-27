using System.IO;
using System.Collections.ObjectModel;
using System.Reflection;
using System.Windows.Input;
using RicoRecovery.App.Mvvm;
using RicoRecovery.App.Services;
using RicoRecovery.Core.Models;

namespace RicoRecovery.App.ViewModels;

public sealed class HomeViewModel : PageViewModel
{
    private readonly AppServices services;
    private readonly AppState state;
    private string? errorText;

    public HomeViewModel(AppServices services, AppState state)
        : base("Startseite", string.Empty)
    {
        this.services = services;
        this.state = state;

        ChooseDiskCommand = new RelayCommand(() => state.Navigate(PageId.DiskSelection));
        OpenImageCommand = new RelayCommand(OpenImage);
        StartQuickCommand = new RelayCommand(() => Start(ScanMethod.QuickScan));
        StartDeepCommand = new RelayCommand(() => Start(ScanMethod.DeepScan));
        StartPartitionCommand = new RelayCommand(() => Start(ScanMethod.PartitionAnalysis));
    }

    public string VersionText =>
        $"Version {Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0"}";

    public IReadOnlyList<string> SafetyPrinciples { get; } =
    [
        "Originaldatenträger werden ausschließlich lesend geöffnet.",
        "Wiederhergestellte Dateien werden niemals auf dem Quelldatenträger gespeichert.",
        "Bei SSDs können TRIM und Garbage Collection gelöschte Daten bereits unwiederbringlich entfernt haben.",
        "Eine erfolgreiche Wiederherstellung wird nie garantiert."
    ];

    public ObservableCollection<RecentSessionViewModel> Recent { get; } = [];

    public bool NoRecent => Recent.Count == 0;

    public string? ErrorText
    {
        get => errorText;
        private set => SetProperty(ref errorText, value);
    }

    public ICommand ChooseDiskCommand { get; }

    public ICommand OpenImageCommand { get; }

    public ICommand StartQuickCommand { get; }

    public ICommand StartDeepCommand { get; }

    public ICommand StartPartitionCommand { get; }

    public override void OnNavigatedTo()
    {
        Recent.Clear();

        if (!state.IsScanRunning)
        {
            try
            {
                foreach (var session in services.Sessions.List().Take(3))
                {
                    Recent.Add(new RecentSessionViewModel(session));
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                ErrorText = "Die letzten Sitzungen konnten nicht gelesen werden: " + exception.Message;
            }
        }

        OnPropertyChanged(nameof(NoRecent));
    }

    private void Start(ScanMethod method)
    {
        state.PreferredMethod = method;
        state.Navigate(state.Source is null ? PageId.DiskSelection : PageId.ScanMethods);
    }

    private void OpenImage()
    {
        var source = ImagePicker.Pick(out var error);
        ErrorText = error;

        if (source is null)
        {
            return;
        }

        state.Source = source;
        state.Navigate(PageId.ScanMethods);
    }
}
