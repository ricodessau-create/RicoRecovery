using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows.Input;
using RicoRecovery.App.Mvvm;
using RicoRecovery.App.Services;
using RicoRecovery.Infrastructure;

namespace RicoRecovery.App.ViewModels;

public sealed class SettingsViewModel : PageViewModel
{
    private readonly AppServices services;
    private string retentionText = string.Empty;
    private string blockSizeText = string.Empty;
    private string retriesText = string.Empty;
    private bool computeHash;
    private bool verifyAfterCreate;
    private string? errorText;
    private string? infoText;

    public SettingsViewModel(AppServices services)
        : base("Einstellungen", "Passe an, wie lange Sitzungen aufbewahrt werden und wie Abbilder erstellt werden.")
    {
        this.services = services;

        SaveCommand = new RelayCommand(Save);
        ResetCommand = new RelayCommand(Reset);
        OpenDataFolderCommand = new RelayCommand(OpenDataFolder);

        Load(services.Settings);
    }

    public ICommand SaveCommand { get; }

    public ICommand ResetCommand { get; }

    public ICommand OpenDataFolderCommand { get; }

    public string DataDirectory => services.DataDirectory;

    public string RetentionRange => $"Erlaubt: {AppSettings.MinimumRetentionDays} bis {AppSettings.MaximumRetentionDays} Tage";

    public string BlockSizeRange => $"Erlaubt: {AppSettings.MinimumBlockSizeMiB} bis {AppSettings.MaximumBlockSizeMiB} MiB";

    public string RetriesRange => $"Erlaubt: 0 bis {AppSettings.MaximumRetries}";

    public string RetentionText
    {
        get => retentionText;
        set => SetProperty(ref retentionText, value);
    }

    public string BlockSizeText
    {
        get => blockSizeText;
        set => SetProperty(ref blockSizeText, value);
    }

    public string RetriesText
    {
        get => retriesText;
        set => SetProperty(ref retriesText, value);
    }

    public bool ComputeHash
    {
        get => computeHash;
        set => SetProperty(ref computeHash, value);
    }

    public bool VerifyAfterCreate
    {
        get => verifyAfterCreate;
        set => SetProperty(ref verifyAfterCreate, value);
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

    public override void OnNavigatedTo()
    {
        ErrorText = null;
        InfoText = null;
        Load(services.Settings);
    }

    private void Load(AppSettings settings)
    {
        RetentionText = settings.SessionRetentionDays.ToString(CultureInfo.CurrentCulture);
        BlockSizeText = settings.ImageBlockSizeMiB.ToString(CultureInfo.CurrentCulture);
        RetriesText = settings.ImageMaxRetries.ToString(CultureInfo.CurrentCulture);
        ComputeHash = settings.ImageComputeHash;
        VerifyAfterCreate = settings.ImageVerifyAfterCreate;
    }

    private void Save()
    {
        ErrorText = null;
        InfoText = null;

        if (!TryParse(RetentionText, AppSettings.MinimumRetentionDays, AppSettings.MaximumRetentionDays, out var retention))
        {
            ErrorText = $"Die Aufbewahrungsdauer muss eine ganze Zahl von {AppSettings.MinimumRetentionDays} bis {AppSettings.MaximumRetentionDays} sein.";

            return;
        }

        if (!TryParse(BlockSizeText, AppSettings.MinimumBlockSizeMiB, AppSettings.MaximumBlockSizeMiB, out var blockSize))
        {
            ErrorText = $"Die Blockgröße muss eine ganze Zahl von {AppSettings.MinimumBlockSizeMiB} bis {AppSettings.MaximumBlockSizeMiB} sein.";

            return;
        }

        if (!TryParse(RetriesText, 0, AppSettings.MaximumRetries, out var retries))
        {
            ErrorText = $"Die Anzahl der Wiederholungen muss eine ganze Zahl von 0 bis {AppSettings.MaximumRetries} sein.";

            return;
        }

        try
        {
            services.UpdateSettings(new AppSettings(retention, blockSize, retries, ComputeHash, VerifyAfterCreate));
            InfoText = "Die Einstellungen wurden gespeichert.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ErrorText = "Die Einstellungen konnten nicht gespeichert werden: " + exception.Message;
        }
    }

    private void Reset()
    {
        ErrorText = null;
        InfoText = "Standardwerte geladen. Mit „Speichern“ übernehmen.";
        Load(AppSettings.Default);
    }

    private void OpenDataFolder()
    {
        try
        {
            Directory.CreateDirectory(services.DataDirectory);
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + services.DataDirectory + "\"") { UseShellExecute = true });
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            ErrorText = "Der Ordner konnte nicht geöffnet werden: " + exception.Message;
        }
    }

    private static bool TryParse(string text, int minimum, int maximum, out int value) =>
        int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out value) && value >= minimum && value <= maximum;
}
