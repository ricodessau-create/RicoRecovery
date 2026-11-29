using RicoRecovery.Core.Abstractions;
using RicoRecovery.Core.Formatting;
using RicoRecovery.Core.Models;

namespace RicoRecovery.Core.Safety;

public sealed class SafetyAdvisor
{
    private readonly IDiskTopology topology;

    public SafetyAdvisor(IDiskTopology topology)
    {
        ArgumentNullException.ThrowIfNull(topology);

        this.topology = topology;
    }

    public SafetyReport EvaluateSource(PhysicalDiskInfo disk, bool requiresPhysicalAccess)
    {
        ArgumentNullException.ThrowIfNull(disk);

        var findings = new List<SafetyFinding>();

        if (requiresPhysicalAccess && !topology.IsAdministrator)
        {
            findings.Add(new SafetyFinding(
                "NOT_ADMIN",
                SafetySeverity.Warning,
                "Für den direkten Lesezugriff auf physische Datenträger sind Administratorrechte erforderlich. Starte RicoRecovery als Administrator.",
                false));
        }

        if (topology.SystemDiskIndices.Contains(disk.Index))
        {
            findings.Add(new SafetyFinding(
                "SYSTEM_DISK",
                SafetySeverity.Warning,
                "Dies ist der Systemdatenträger. Auf ihm laufen Programme, die ständig Daten schreiben. Dadurch können gelöschte Dateien überschrieben werden.",
                true));
        }

        if (disk.IsSolidState == true)
        {
            findings.Add(new SafetyFinding(
                "SSD_TRIM",
                SafetySeverity.Warning,
                "Dieser Datenträger ist eine SSD. Durch TRIM und Garbage Collection können gelöschte Speicherbereiche bereits physisch geleert sein. Eine Wiederherstellung kann nicht garantiert werden.",
                false));
        }

        findings.Add(new SafetyFinding(
            "OTHER_WRITERS",
            SafetySeverity.Warning,
            "Beende vor dem Scan alle Programme, die auf diesen Datenträger schreiben, und speichere keine neuen Dateien darauf. Jeder Schreibzugriff kann gelöschte Daten dauerhaft überschreiben.",
            true));

        return new SafetyReport(findings);
    }

    public SafetyReport EvaluateDestination(
        string destinationPath,
        IReadOnlyCollection<int> sourceDiskIndices,
        string? sourcePath,
        long requiredBytes)
    {
        ArgumentNullException.ThrowIfNull(sourceDiskIndices);

        var findings = new List<SafetyFinding>();

        if (string.IsNullOrWhiteSpace(destinationPath))
        {
            findings.Add(InvalidDestination());

            return new SafetyReport(findings);
        }

        string fullPath;

        try
        {
            fullPath = Path.GetFullPath(destinationPath);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            findings.Add(InvalidDestination());

            return new SafetyReport(findings);
        }

        if (!string.IsNullOrWhiteSpace(sourcePath))
        {
            var drive = SafetyGuard.EvaluateDestination(sourcePath, fullPath);

            if (!drive.IsSafe)
            {
                findings.Add(new SafetyFinding("SAME_DRIVE", SafetySeverity.Block, drive.Message, false));
            }
        }

        var destinationDisks = topology.DiskIndicesOfPath(fullPath);

        if (destinationDisks.Count == 0)
        {
            findings.Add(new SafetyFinding(
                "DEST_UNKNOWN",
                SafetySeverity.Warning,
                "Der physische Datenträger des Ziels konnte nicht ermittelt werden. Stelle sicher, dass das Ziel nicht auf dem Quelldatenträger liegt.",
                true));
        }
        else if (destinationDisks.Any(index => sourceDiskIndices.Contains(index)))
        {
            findings.Add(new SafetyFinding(
                "SAME_DISK",
                SafetySeverity.Block,
                "Das Ziel liegt auf demselben physischen Datenträger wie die Quelle. Wiederhergestellte Dateien könnten noch nicht gesicherte Daten überschreiben. Wähle ein Ziel auf einem anderen Datenträger.",
                false));
        }

        var free = topology.FreeBytes(fullPath);

        if (free is { } available && available < requiredBytes)
        {
            findings.Add(new SafetyFinding(
                "NO_SPACE",
                SafetySeverity.Block,
                $"Auf dem Ziel ist nicht genug Speicherplatz frei: benötigt {SizeFormatter.Format(requiredBytes)}, frei {SizeFormatter.Format(available)}.",
                false));
        }

        return new SafetyReport(findings);
    }

    private static SafetyFinding InvalidDestination() =>
        new("DEST_INVALID", SafetySeverity.Block, "Es wurde kein gültiger Zielordner angegeben.", false);
}
