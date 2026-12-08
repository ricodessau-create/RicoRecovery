using RicoRecovery.Core.Models;

namespace RicoRecovery.App.ViewModels;

public sealed class RecentSessionViewModel
{
    public RecentSessionViewModel(ScanSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        var method = session.Method switch
        {
            ScanMethod.QuickScan => "Schnellscan",
            ScanMethod.DeepScan => "Tiefenscan",
            _ => "Partitionsanalyse"
        };

        Title = $"{session.Created:dd.MM.yyyy HH:mm} · {method} · {session.SourceName}";

        CountText = session.Method == ScanMethod.PartitionAnalysis
            ? $"{session.Volumes.Count} Dateisysteme"
            : $"{session.FilesFound:N0} Einträge";

        (StatusText, StatusKind) = session.Status switch
        {
            SessionStatus.Completed => ("Abgeschlossen", "Success"),
            SessionStatus.Running => ("Läuft", "Info"),
            SessionStatus.Cancelled => (session.CanResume ? "Fortsetzbar" : "Abgebrochen", "Warning"),
            _ => ("Fehlgeschlagen", "Danger")
        };
    }

    public string Title { get; }

    public string CountText { get; }

    public string StatusText { get; }

    public string StatusKind { get; }
}
