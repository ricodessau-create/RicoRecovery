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
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        ApplyGermanCulture();

        DispatcherUnhandledException += OnUnhandledException;

        var services = new AppServices(AppServices.DefaultDataDirectory());
        services.Sessions.MarkInterrupted();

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
            "RicoRecovery",
            MessageBoxButton.OK,
            MessageBoxImage.Error);

        e.Handled = true;
    }
}
