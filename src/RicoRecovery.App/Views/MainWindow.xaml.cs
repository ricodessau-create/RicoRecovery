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

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        WindowEffects.ApplyDarkTitleBar(this);
    }
}
