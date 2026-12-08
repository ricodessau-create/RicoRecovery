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
    private readonly AppState state;
    private readonly PreviewLoader loader = new();
    private string status = "Wähle eine Datei aus der Ergebnisliste.";
    private string previewText = string.Empty;
    private string hexDump = string.Empty;
    private string kindText = string.Empty;
    private string? warning;
    private bool isLoading;
    private ImageSource? previewImage;

    public PreviewViewModel(AppState state) : base("Dateivorschau", "Sichere Vorschau – die Quelldatei wird nicht verändert.")
    {
        this.state = state;
        BackCommand = new RelayCommand(() => state.Navigate(PageId.FoundFiles));
        LoadCommand = new RelayCommand(() => _ = LoadAsync(), () => state.SelectedEntry is not null && state.Source is not null);
    }

    public ICommand BackCommand { get; }
    public ICommand LoadCommand { get; }
    public string Status { get => status; private set => SetProperty(ref status, value); }
    public string PreviewText { get => previewText; private set => SetProperty(ref previewText, value); }
    public string HexDump { get => hexDump; private set => SetProperty(ref hexDump, value); }
    public string KindText { get => kindText; private set => SetProperty(ref kindText, value); }
    public string? Warning { get => warning; private set { if (SetProperty(ref warning, value)) OnPropertyChanged(nameof(HasWarning)); } }
    public bool HasWarning => !string.IsNullOrWhiteSpace(warning);
    public bool IsLoading { get => isLoading; private set => SetProperty(ref isLoading, value); }
    public ImageSource? PreviewImage { get => previewImage; private set { if (SetProperty(ref previewImage, value)) OnPropertyChanged(nameof(HasImagePreview)); } }
    public bool HasImagePreview => PreviewImage is not null;

    public override void OnNavigatedTo()
    {
        if (state.SelectedEntry is not null && state.Source?.Key == state.ResultsSourceKey)
            _ = LoadAsync();
        else
            Status = "Die Vorschau benötigt die ursprüngliche Scanquelle. Wähle den Datenträger erneut aus und starte den Scan.";
    }

    private async Task LoadAsync()
    {
        if (state.SelectedEntry is not { } entry || state.Source is not { } source || source.Key != state.ResultsSourceKey)
        {
            Status = "Keine Datei oder Scanquelle ausgewählt.";
            return;
        }

        IsLoading = true;
        PreviewText = string.Empty;
        HexDump = string.Empty;
        PreviewImage = null;
        Warning = null;
        try
        {
            using var block = await source.OpenAsync(CancellationToken.None);
            var content = await loader.LoadAsync(block, entry, PreviewOptions.Default);
            KindText = $"{content.Kind} · .{content.Extension} · {content.TotalSize:N0} Bytes";
            PreviewText = content.Text ?? string.Empty;
            HexDump = content.HexDump;
            Warning = content.Warning;
            if (content.Kind == PreviewKind.Image && content.Data.Length > 0)
            {
                try
                {
                    var bitmap = new BitmapImage();
                    using var imageStream = new MemoryStream(content.Data);
                    bitmap.BeginInit();
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    bitmap.StreamSource = imageStream;
                    bitmap.EndInit();
                    bitmap.Freeze();
                    PreviewImage = bitmap;
                }
                catch (Exception imageException) when (imageException is IOException or NotSupportedException or InvalidOperationException)
                {
                    var imageWarning = "Das Bildformat konnte nicht dargestellt werden: " + imageException.Message;
                    Warning = string.IsNullOrWhiteSpace(Warning) ? imageWarning : Warning + Environment.NewLine + imageWarning;
                }
            }
            Status = content.Kind switch
            {
                PreviewKind.Text => "Textvorschau geladen.",
                PreviewKind.Binary => "Binärdaten – Hexadezimalansicht.",
                PreviewKind.Image => PreviewImage is null ? "Bilddaten geladen, aber die Darstellung ist fehlgeschlagen." : "Bildvorschau geladen.",
                PreviewKind.Pdf => "PDF erkannt. Die Rohdaten wurden geladen; ein PDF-Viewer ist noch nicht integriert.",
                PreviewKind.Audio => "Audiodatei erkannt. Es wird keine Wiedergabe gestartet.",
                PreviewKind.Video => "Videodatei erkannt. Es wird keine Wiedergabe gestartet.",
                _ => "Keine Vorschau verfügbar."
            };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Status = "Vorschau fehlgeschlagen: " + exception.Message;
        }
        finally
        {
            IsLoading = false;
        }
    }
}
