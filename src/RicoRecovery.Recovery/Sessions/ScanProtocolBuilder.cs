using System.Globalization;
using System.Text;
using RicoRecovery.Core.Formatting;
using RicoRecovery.Core.Models;

namespace RicoRecovery.Recovery.Sessions;

public static class ScanProtocolBuilder
{
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    public static string Build(ScanSession session, IReadOnlyList<ScanLogEntry> log, IReadOnlyList<RecoveryFileResult> recovery)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(log);
        ArgumentNullException.ThrowIfNull(recovery);

        var builder = new StringBuilder();

        builder.AppendLine("RicoRecovery – Scanprotokoll");
        builder.AppendLine(new string('=', 64));

        Add(builder, "Datum und Uhrzeit", session.Created.ToString("dd.MM.yyyy HH:mm:ss", German));
        Add(builder, "Letzte Änderung", session.Updated.ToString("dd.MM.yyyy HH:mm:ss", German));
        Add(builder, "Datenträger", session.SourceName);
        Add(builder, "Datenträgergröße", $"{SizeFormatter.Format(session.SourceLength)} ({session.SourceLength.ToString("N0", German)} Bytes)");
        Add(builder, "Sektorgröße", $"{session.SectorSize} Bytes");
        Add(builder, "Partitionsschema", session.PartitionScheme ?? "nicht ermittelt");

        if (session.Volumes.Count == 0)
        {
            Add(builder, "Erkannte Partitionen", "keine");
        }
        else
        {
            builder.AppendLine("Erkannte Partitionen:");

            foreach (var volume in session.Volumes)
            {
                var label = string.IsNullOrWhiteSpace(volume.Label) ? string.Empty : $", Beschriftung \"{volume.Label}\"";

                builder.AppendLine(
                    $"  Partition {volume.Index + 1}: {volume.Type}, Beginn {volume.Offset.ToString("N0", German)}, Größe {SizeFormatter.Format(volume.Length)}{label}");
            }
        }

        var systems = session.Volumes.Select(volume => volume.Type.ToString()).Distinct().ToList();

        Add(builder, "Erkanntes Dateisystem", systems.Count == 0 ? "keines erkannt (RAW)" : string.Join(", ", systems));
        Add(builder, "Scanverfahren", MethodName(session.Method));
        Add(builder, "Status", StatusName(session.Status));
        Add(builder, "Scanfortschritt", session.Progress.ToString("P0", German));
        Add(builder, "Anzahl gefundener Dateien", $"{session.FilesFound.ToString("N0", German)} (davon gelöscht: {session.DeletedFound.ToString("N0", German)})");
        Add(builder, "Fehlerhafte Sektoren", session.BadSectors.ToString("N0", German));
        Add(builder, "Wiederhergestellte Dateien", session.RecoveredFiles.ToString("N0", German));
        Add(builder, "Aufgetretene Fehler", Math.Max(session.ErrorCount, log.Count(entry => entry.Level == LogLevels.Error)).ToString("N0", German));

        if (session.CanResume)
        {
            Add(builder, "Fortsetzbar", $"ja, ab Offset {session.Checkpoint!.Value.ToString("N0", German)}");
        }

        if (!string.IsNullOrWhiteSpace(session.Summary))
        {
            Add(builder, "Zusammenfassung", session.Summary);
        }

        if (session.Warnings.Count > 0)
        {
            builder.AppendLine("Hinweise:");

            foreach (var warning in session.Warnings)
            {
                builder.AppendLine("  - " + warning);
            }
        }

        if (recovery.Count > 0)
        {
            builder.AppendLine();
            builder.AppendLine($"Wiederherstellung ({recovery.Count} Dateien)");
            builder.AppendLine(new string('-', 64));

            foreach (var result in recovery)
            {
                var target = result.DestinationPath is null ? string.Empty : " -> " + result.DestinationPath;

                builder.AppendLine($"{OutcomeName(result.Outcome)}  {result.SourcePath}{target}  {result.Message}");
            }
        }

        builder.AppendLine();
        builder.AppendLine($"Ereignisse ({log.Count})");
        builder.AppendLine(new string('-', 64));

        foreach (var entry in log)
        {
            builder.AppendLine($"{entry.Timestamp.ToString("HH:mm:ss.fff", German)}  {entry.Level,-8}  {entry.Message}");
        }

        return builder.ToString();
    }

    private static void Add(StringBuilder builder, string label, string value) =>
        builder.Append(label).Append(": ").AppendLine(value);

    private static string MethodName(ScanMethod method) => method switch
    {
        ScanMethod.QuickScan => "Schnellscan",
        ScanMethod.DeepScan => "Tiefenscan",
        _ => "Partitionsanalyse"
    };

    private static string StatusName(SessionStatus status) => status switch
    {
        SessionStatus.Running => "Läuft",
        SessionStatus.Completed => "Abgeschlossen",
        SessionStatus.Cancelled => "Abgebrochen",
        _ => "Fehlgeschlagen"
    };

    private static string OutcomeName(RecoveryOutcome outcome) => outcome switch
    {
        RecoveryOutcome.Recovered => "Wiederhergestellt",
        RecoveryOutcome.RecoveredWithErrors => "Mit Fehlern",
        RecoveryOutcome.SkippedDuplicate => "Dublette",
        RecoveryOutcome.SkippedExcluded => "Ausgeschlossen",
        _ => "Fehlgeschlagen"
    };
}
