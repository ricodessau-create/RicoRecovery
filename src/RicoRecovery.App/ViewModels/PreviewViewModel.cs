using System.IO;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RicoRecovery.App.Mvvm;
using RicoRecovery.App.Services;
using RicoRecovery.Core.Models;
using RicoRecovery.Recovery.Restore;

namespace RicoRecovery.App.ViewModels;

public sealed class PreviewViewModel : PageViewModel
{
    private const int TextTab = 0;
    private const int ImageTab = 1;

    private readonly AppState state;
    private readonly PreviewLoader loader = new();
    private int loadVersion;
    private string status = "Wähle eine Datei aus der Ergebnisliste.";
    private string previewText = string.Empty;
    private string hexDump = string.Empty;
    private string kindText = string.Empty;
    private string? warning;
    private bool isLoading;
    private int selectedTab = TextTab;
    private ImageSource? previewImage;

    public PreviewViewModel(AppState state)
        : base("Dateivorschau", "Sichere Vorschau – die Quelldatei wird nicht verändert.")
    {
        this.state = state;
        BackCommand = new RelayCommand(() => state.Navigate(PageId.FoundFiles));
        LoadCommand = new RelayCommand(() => _ = LoadAsync(), () => state.SelectedEntry is not null && state.Source is not null && !IsLoading);
    }

    public ICommand BackCommand { get; }

    public ICommand LoadCommand { get; }

    public string Status
    {
        get => status;
        private set => SetProperty(ref status, value);
    }

    public string PreviewText
    {
        get => previewText;
        private set => SetProperty(ref previewText, value);
    }

    public string HexDump
    {
        get => hexDump;
        private set => SetProperty(ref hexDump, value);
    }

    public string KindText
    {
        get => kindText;
        private set => SetProperty(ref kindText, value);
    }

    public string? Warning
    {
        get => warning;
        private set
        {
            if (SetProperty(ref warning, value))
            {
                OnPropertyChanged(nameof(HasWarning));
            }
        }
    }

    public bool HasWarning => !string.IsNullOrWhiteSpace(warning);

    public bool IsLoading
    {
        get => isLoading;
        private set => SetProperty(ref isLoading, value);
    }

    public int SelectedTab
    {
        get => selectedTab;
        set => SetProperty(ref selectedTab, value);
    }

    public ImageSource? PreviewImage
    {
        get => previewImage;
        private set
        {
            if (SetProperty(ref previewImage, value))
            {
                OnPropertyChanged(nameof(HasImagePreview));
            }
        }
    }

    public bool HasImagePreview => previewImage is not null;

    public override void OnNavigatedTo()
    {
        if (state.SelectedEntry is not null && state.Source is not null && state.Source.Key == state.ResultsSourceKey)
        {
            _ = LoadAsync();
        }
        else
        {
            Status = "Die Vorschau benötigt die ursprüngliche Scanquelle. Wähle den Datenträger erneut aus und starte den Scan.";
        }
    }

    private async Task LoadAsync()
    {
        if (state.SelectedEntry is not { } entry || state.Source is not { } source || source.Key != state.ResultsSourceKey)
        {
            Status = "Keine Datei oder Scanquelle ausgewählt.";

            return;
        }

        var version = ++loadVersion;
        IsLoading = true;
        Status = "Vorschau wird geladen …";
        PreviewText = string.Empty;
        HexDump = string.Empty;
        KindText = string.Empty;
        PreviewImage = null;
        SelectedTab = TextTab;
        Warning = null;

        try
        {
            using var block = await source.OpenAsync(CancellationToken.None);
            var content = await Task.Run(() => loader.LoadAsync(block, entry, PreviewOptions.Default));

            if (version != loadVersion)
            {
                return;
            }

            KindText = $"{content.Kind} · .{content.Extension} · {content.TotalSize:N0} Bytes";
            PreviewText = content.Text ?? string.Empty;
            HexDump = content.HexDump;

            var imageWarning = content.Kind == PreviewKind.Image ? TryLoadImage(content.Data) : null;

            Warning = JoinWarnings(imageWarning, content.Warning);

            if (previewImage is not null)
            {
                SelectedTab = ImageTab;
            }

            Status = content.Kind switch
            {
                PreviewKind.Text => "Textvorschau geladen.",
                PreviewKind.Binary => "Binärdaten – Hexadezimalansicht.",
                PreviewKind.Image => previewImage is not null
                    ? "Bildvorschau geladen."
                    : "Bild erkannt, konnte aber nicht dargestellt werden. Die Rohdaten stehen in der Hexadezimalansicht.",
                PreviewKind.Pdf => "PDF erkannt. Es gibt keine integrierte PDF-Anzeige; die Rohdaten stehen in der Hexadezimalansicht.",
                PreviewKind.Audio => "Audiodatei erkannt. Die Vorschau spielt keine Audiodaten ab.",
                PreviewKind.Video => "Videodatei erkannt. Die Vorschau spielt keine Videodaten ab.",
                _ => "Keine Vorschau verfügbar."
            };
        }
        catch (Exception exception)
        {
            Status = "Vorschau fehlgeschlagen: " + exception.Message;
        }
        finally
        {
            if (version == loadVersion)
            {
                IsLoading = false;
            }
        }
    }

    private string? TryLoadImage(byte[] data)
    {
        if (data.Length == 0)
        {
            return null;
        }

        try
        {
            var bitmap = new BitmapImage();

            using var stream = new MemoryStream(data);

            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();

            PreviewImage = bitmap;

            return null;
        }
        catch (Exception exception)
        {
            return "Das Bildformat konnte nicht dargestellt werden: " + exception.Message;
        }
    }

    private static string? JoinWarnings(string? first, string? second)
    {
        var parts = new[] { first, second }.Where(part => !string.IsNullOrWhiteSpace(part)).ToArray();

        return parts.Length == 0 ? null : string.Join(" ", parts);
    }
}
