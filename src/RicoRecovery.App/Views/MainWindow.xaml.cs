using System.ComponentModel;
using System.Windows;
using RicoRecovery.App.Services;
using RicoRecovery.App.ViewModels;

namespace RicoRecovery.App.Views;

public partial class MainWindow : Window
{
    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();

        DataContext = viewModel;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);

        if (DataContext is MainViewModel { IsBusy: true }
            && MessageBox.Show(
                this,
                "Es läuft noch ein Vorgang. Beim Beenden wird er abgebrochen.\n\nTrotzdem beenden?",
                "DataRescue beenden",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            e.Cancel = true;
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        WindowEffects.ApplyDarkTitleBar(this);
    }
}
