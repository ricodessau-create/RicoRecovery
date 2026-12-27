using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using RicoRecovery.Core.Models;

namespace RicoRecovery.Recovery.Sessions;

public static class SessionExporter
{
    private static readonly JsonSerializerOptions ExportOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static async Task ExportAsync(
        SessionStore store,
        Guid id,
        string destinationPath,
        SessionExportFormat format,
        string? minimumLevel = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);

        var session = store.Load(id) ?? throw new InvalidOperationException("Die Sitzung wurde nicht gefunden.");
        var fullPath = Path.GetFullPath(destinationPath);

        if (fullPath.StartsWith(store.RootDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Der Exportpfad liegt im Sitzungsverzeichnis. Wähle einen anderen Ort.");
        }

        var log = await store.ReadLogAsync(id, minimumLevel, cancellationToken).ConfigureAwait(false);
        var recovery = new List<RecoveryFileResult>();

        await foreach (var result in store.ReadRecoveryAsync(id, cancellationToken).ConfigureAwait(false))
        {
            recovery.Add(result);
        }

        var content = format switch
        {
            SessionExportFormat.Text => ScanProtocolBuilder.Build(session, log, recovery),
            SessionExportFormat.Json => JsonSerializer.Serialize(new ExportDocument(session, log, recovery), ExportOptions),
            SessionExportFormat.Csv => BuildCsv(log),
            _ => throw new ArgumentOutOfRangeException(nameof(format))
        };

        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

        await File.WriteAllTextAsync(fullPath, content, new UTF8Encoding(true), cancellationToken).ConfigureAwait(false);
    }

    private static string BuildCsv(IReadOnlyList<ScanLogEntry> log)
    {
        var builder = new StringBuilder();

        builder.AppendLine("Zeit;Stufe;Meldung");

        foreach (var entry in log)
        {
            builder
                .Append(entry.Timestamp.ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture))
                .Append(';')
                .Append(Escape(entry.Level))
                .Append(';')
                .AppendLine(Escape(entry.Message));
        }

        return builder.ToString();
    }

    private static string Escape(string value)
    {
        var safe = value.Length > 0 && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r' ? "'" + value : value;

        return "\"" + safe.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }

    private sealed record ExportDocument(
        ScanSession Session,
        IReadOnlyList<ScanLogEntry> Log,
        IReadOnlyList<RecoveryFileResult> Recovery);
}
