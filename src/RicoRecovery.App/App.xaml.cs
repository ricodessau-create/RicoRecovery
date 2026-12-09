using System.Globalization;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;
using RicoRecovery.App.Services;
using RicoRecovery.App.ViewModels;
using RicoRecovery.App.Views;

namespace RicoRecovery.App;

public partial class App : Application
{
    private const int SessionRetentionDays = 90;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        ApplyGermanCulture();

        DispatcherUnhandledException += OnUnhandledException;

        var services = new AppServices(AppServices.DefaultDataDirectory());

        try
        {
            services.Sessions.MarkInterrupted();
            services.Sessions.PurgeOlderThan(DateTimeOffset.UtcNow.AddDays(-SessionRetentionDays));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }

        var state = new AppState();
        var viewModel = new MainViewModel(services, state);
        var window = new MainWindow(viewModel);

        MainWindow = window;
        window.Show();
    }

    private static void ApplyGermanCulture()
    {
        var culture = CultureInfo.GetCultureInfo("de-DE");

        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        Thread.CurrentThread.CurrentCulture = culture;
        Thread.CurrentThread.CurrentUICulture = culture;

        FrameworkElement.LanguageProperty.OverrideMetadata(
            typeof(FrameworkElement),
            new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(culture.IetfLanguageTag)));
    }

    private static void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(
            "Es ist ein unerwarteter Fehler aufgetreten:\n\n" + e.Exception.Message + "\n\nDeine Quelldaten wurden dabei nicht verändert.",
            "DataRescue by RicoDessau",
            MessageBoxButton.OK,
            MessageBoxImage.Error);

        e.Handled = true;
    }
}
