using RicoRecovery.Core.Models;

namespace RicoRecovery.Core.Evaluation;

public static class RecoverabilityEvaluator
{
    public static RecoverabilityAssessment Evaluate(
        FileSystemEntry entry,
        ContentValidation validation = ContentValidation.NotChecked,
        long unreadableBytes = 0)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (entry.IsDirectory)
        {
            return new RecoverabilityAssessment(RecoverabilityStatus.VeryGood, ["Ordner enthalten selbst keine Dateidaten."]);
        }

        if (entry.Size == 0)
        {
            return new RecoverabilityAssessment(RecoverabilityStatus.VeryGood, ["Die Datei ist leer."]);
        }

        var reasons = new List<string>();
        var covered = entry.ResidentData is not null ? entry.ResidentData.Length : entry.DataRuns.Sum(run => run.Length);

        if (covered <= 0)
        {
            reasons.Add("Es sind keine Datenbereiche bekannt." + (entry.Note is null ? string.Empty : " " + entry.Note));

            return new RecoverabilityAssessment(RecoverabilityStatus.NotReconstructable, reasons);
        }

        var status = RecoverabilityStatus.VeryGood;

        if (covered < entry.Size)
        {
            status = RecoverabilityStatus.PartiallyDamaged;
            reasons.Add($"Die bekannten Datenbereiche decken nur {covered} von {entry.Size} Bytes ab.");
        }
        else
        {
            string reason;

            (status, reason) = entry.Availability switch
            {
                DataAvailability.Allocated => (
                    RecoverabilityStatus.VeryGood,
                    "Die Datei ist im Dateisystem eingetragen, die Datenbereiche sind vollständig bekannt."),
                DataAvailability.Unallocated when entry.FileSystem is FileSystemType.Fat16 or FileSystemType.Fat32 => (
                    RecoverabilityStatus.Limited,
                    "Gelöscht: Die Clusterkette ist nicht mehr vorhanden, eine zusammenhängende Belegung wird angenommen. Die Cluster sind weiterhin frei."),
                DataAvailability.Unallocated => (
                    RecoverabilityStatus.VeryGood,
                    "Gelöscht: Die Datenbereiche stammen aus den Metadaten und sind laut Belegungstabelle weiterhin frei."),
                DataAvailability.PartiallyReallocated => (
                    RecoverabilityStatus.PartiallyDamaged,
                    "Ein Teil der Cluster wurde inzwischen neu belegt und ist überschrieben."),
                DataAvailability.Reallocated => (
                    RecoverabilityStatus.NotReconstructable,
                    "Alle Cluster wurden inzwischen neu belegt, der Inhalt ist überschrieben."),
                _ => (
                    RecoverabilityStatus.Uncertain,
                    "Der Belegungsstatus der Datenbereiche konnte nicht ermittelt werden.")
            };

            reasons.Add(reason);
        }

        status = ApplyValidation(status, validation, reasons);
        status = ApplyUnreadable(status, unreadableBytes, reasons);

        return new RecoverabilityAssessment(status, reasons);
    }

    public static RecoverabilityAssessment Evaluate(CarvedFile carved, long unreadableBytes = 0)
    {
        ArgumentNullException.ThrowIfNull(carved);

        var reasons = new List<string>();

        var status = carved.Integrity switch
        {
            IntegrityStatus.Valid => RecoverabilityStatus.VeryGood,
            IntegrityStatus.Plausible => RecoverabilityStatus.Limited,
            IntegrityStatus.Truncated => RecoverabilityStatus.PartiallyDamaged,
            IntegrityStatus.Damaged => RecoverabilityStatus.PartiallyDamaged,
            _ => RecoverabilityStatus.Uncertain
        };

        reasons.Add(carved.Integrity switch
        {
            IntegrityStatus.Valid => "Die Dateistruktur wurde vollständig geprüft.",
            IntegrityStatus.Plausible => "Die Dateistruktur ist plausibel, der Inhalt konnte nicht geprüft werden.",
            IntegrityStatus.Truncated => "Das Dateiende wurde nicht gefunden, die Datei ist vermutlich unvollständig.",
            IntegrityStatus.Damaged => "Eine Prüfsumme oder die Struktur stimmt nicht.",
            _ => "Die Dateigröße ist nur geschätzt."
        });

        return new RecoverabilityAssessment(ApplyUnreadable(status, unreadableBytes, reasons), reasons);
    }

    public static RecoverabilityAssessment Evaluate(ReconstructedFile file, long unreadableBytes = 0)
    {
        ArgumentNullException.ThrowIfNull(file);

        var reasons = new List<string>();
        var status = file.Integrity == IntegrityStatus.Valid ? RecoverabilityStatus.VeryGood : RecoverabilityStatus.Limited;

        reasons.Add(file.Method == ReconstructionMethod.BifragmentGap
            ? "Aus zwei Fragmenten zusammengesetzt, die Struktur der zusammengesetzten Datei wurde geprüft."
            : "Die Datei liegt zusammenhängend vor, die Struktur wurde geprüft.");

        if (file.Integrity != IntegrityStatus.Valid)
        {
            reasons.Add("Der Bildinhalt selbst wurde nicht geprüft.");
        }

        return new RecoverabilityAssessment(ApplyUnreadable(status, unreadableBytes, reasons), reasons);
    }

    private static RecoverabilityStatus ApplyValidation(RecoverabilityStatus status, ContentValidation validation, List<string> reasons)
    {
        switch (validation)
        {
            case ContentValidation.Verified:
                reasons.Add("Die Dateistruktur wurde vollständig geprüft, die Länge stimmt mit der Dateigröße überein.");

                return status is RecoverabilityStatus.Limited or RecoverabilityStatus.Uncertain
                    ? RecoverabilityStatus.VeryGood
                    : status;

            case ContentValidation.SizeMismatch:
                reasons.Add("Die Dateistruktur ist gültig, ihre Länge weicht aber von der gespeicherten Dateigröße ab.");

                return status == RecoverabilityStatus.Uncertain ? RecoverabilityStatus.Limited : status;

            case ContentValidation.Damaged:
                reasons.Add("Eine Prüfsumme oder die Dateistruktur stimmt nicht.");

                return Worse(status, RecoverabilityStatus.PartiallyDamaged);

            case ContentValidation.Truncated:
                reasons.Add("Das Dateiende der Struktur wurde nicht gefunden.");

                return Worse(status, RecoverabilityStatus.PartiallyDamaged);

            default:
                return status;
        }
    }

    private static RecoverabilityStatus ApplyUnreadable(RecoverabilityStatus status, long unreadableBytes, List<string> reasons)
    {
        if (unreadableBytes <= 0)
        {
            return status;
        }

        reasons.Add($"{unreadableBytes} Bytes der Datei sind auf dem Datenträger nicht lesbar.");

        return Worse(status, RecoverabilityStatus.PartiallyDamaged);
    }

    private static RecoverabilityStatus Worse(RecoverabilityStatus left, RecoverabilityStatus right) =>
        (RecoverabilityStatus)Math.Max((int)left, (int)right);
}
