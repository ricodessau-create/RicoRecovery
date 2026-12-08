using System.Collections.ObjectModel;
using System.Windows.Input;
using RicoRecovery.App.Mvvm;
using RicoRecovery.App.Services;
using RicoRecovery.Core.Formatting;
using RicoRecovery.Core.Models;

namespace RicoRecovery.App.ViewModels;

public sealed class FoundFilesViewModel : PageViewModel
{
    private readonly AppServices services;
    private readonly AppState state;
    private string filter = string.Empty;
    private bool isLoading;
    private string statusText = "Noch keine Scan-Sitzung ausgewählt.";

    public FoundFilesViewModel(AppServices services, AppState state)
        : base("Gefundene Dateien", "Ergebnisse der letzten Scan-Sitzung.")
    {
        this.services = services;
        this.state = state;
        RefreshCommand = new RelayCommand(() => _ = LoadAsync());
    }

    public ObservableCollection<FoundFileRowViewModel> Files { get; } = [];
    public ICommand RefreshCommand { get; }
    public bool IsLoading { get => isLoading; private set => SetProperty(ref isLoading, value); }
    public string StatusText { get => statusText; private set => SetProperty(ref statusText, value); }
    public string Filter
    {
        get => filter;
        set { if (SetProperty(ref filter, value)) ApplyFilter(); }
    }
    public int TotalCount => Files.Count;
    public int VisibleCount => Files.Count(item => item.IsVisible);

    public override void OnNavigatedTo() => _ = LoadAsync();

    private async Task LoadAsync()
    {
        if (state.LastSessionId is not { } id)
        {
            StatusText = "Es gibt noch keine Scan-Ergebnisse.";
            Files.Clear();
            return;
        }

        IsLoading = true;
        Files.Clear();
        try
        {
            var session = services.Sessions.Load(id);
            if (session is null)
            {
                StatusText = "Die Scan-Sitzung wurde nicht gefunden.";
                return;
            }

            var count = 0;
            await foreach (var item in services.Sessions.ReadItemsAsync(id))
            {
                Files.Add(new FoundFileRowViewModel(item.Entry.Name, item.Entry.Path,
                    item.Entry.Size, item.Entry.IsDirectory, item.Entry.IsDeleted,
                    item.Entry.FileSystem.ToString(), item.Entry.Availability.ToString()));
                count++;
            }

            await foreach (var carved in services.Sessions.ReadCarvedAsync(id))
            {
                Files.Add(new FoundFileRowViewModel(
                    $"{carved.SignatureName}_{carved.Offset:X}.{carved.Extension.TrimStart('.')}",
                    $"[Tiefenscan] Offset 0x{carved.Offset:X}", carved.Length, false, true,
                    "Signaturfund", carved.Integrity.ToString()));
                count++;
            }

            StatusText = $"{session.SourceName} · {session.Created:dd.MM.yyyy HH:mm} · {count:N0} gespeicherte Funde. Die Anzeige allein bestätigt noch keine Wiederherstellbarkeit.";
            ApplyFilter();
            OnPropertyChanged(nameof(TotalCount));
        }
        catch (IOException exception)
        {
            StatusText = "Ergebnisse konnten nicht gelesen werden: " + exception.Message;
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void ApplyFilter()
    {
        foreach (var file in Files)
        {
            file.IsVisible = string.IsNullOrWhiteSpace(filter)
                || file.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)
                || file.Path.Contains(filter, StringComparison.OrdinalIgnoreCase)
                || file.FileSystem.Contains(filter, StringComparison.OrdinalIgnoreCase);
        }
        OnPropertyChanged(nameof(VisibleCount));
    }
}

public sealed class FoundFileRowViewModel : ObservableObject
{
    private bool isVisible = true;
    public FoundFileRowViewModel(string name, string path, long size, bool isDirectory, bool isDeleted, string fileSystem, string condition)
    {
        Name = name; Path = path; SizeText = SizeFormatter.Format(size);
        TypeText = isDirectory ? "Ordner" : System.IO.Path.GetExtension(name).TrimStart('.').ToUpperInvariant();
        StateText = isDeleted ? "Gelöscht / gefunden" : "Vorhanden";
        FileSystem = fileSystem; Condition = condition;
    }
    public string Name { get; }
    public string Path { get; }
    public string SizeText { get; }
    public string TypeText { get; }
    public string StateText { get; }
    public string FileSystem { get; }
    public string Condition { get; }
    public bool IsVisible { get => isVisible; set => SetProperty(ref isVisible, value); }
}
