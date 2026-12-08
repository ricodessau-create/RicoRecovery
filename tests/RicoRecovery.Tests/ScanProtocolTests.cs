using System.Text.Json;
using RicoRecovery.Core.Models;
using RicoRecovery.Infrastructure;
using RicoRecovery.Recovery.Sessions;
using Xunit;

namespace RicoRecovery.Tests;

public sealed class ScanProtocolTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "ricorecovery-protocol-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void ProtocolContainsAllRequiredFields()
    {
        var text = ScanProtocolBuilder.Build(Session(), Log(), []);

        Assert.Contains("Datum und Uhrzeit: 24.11.2026 14:41:07", text);
        Assert.Contains("Datenträger: SanDisk Ultra USB 3.0", text);
        Assert.Contains("Datenträgergröße: 59,6 GB (64.023.257.088 Bytes)", text);
        Assert.Contains("Sektorgröße: 512 Bytes", text);
        Assert.Contains("Partitionsschema: Mbr", text);
        Assert.Contains("Partition 1: Fat32, Beginn 1.048.576", text);
        Assert.Contains("Beschriftung \"KAMERA\"", text);
        Assert.Contains("Erkanntes Dateisystem: Fat32", text);
        Assert.Contains("Scanverfahren: Schnellscan", text);
        Assert.Contains("Status: Abgeschlossen", text);
        Assert.Contains("Scanfortschritt: 100 %", text.Replace('\u00A0', ' '));
        Assert.Contains("Anzahl gefundener Dateien: 12.480 (davon gelöscht: 3.912)", text);
        Assert.Contains("Fehlerhafte Sektoren: 2", text);
        Assert.Contains("Wiederhergestellte Dateien: 146", text);
        Assert.Contains("Aufgetretene Fehler: 1", text);
        Assert.Contains("Nicht lesbarer Sektor", text);
    }

    [Fact]
    public void ProtocolListsRecoveryResultsAndResumeInformation()
    {
        var session = Session() with { Method = ScanMethod.DeepScan, Status = SessionStatus.Cancelled, RangeEnd = 5000, Checkpoint = 2000, Volumes = [] };
        var recovery = new[] { new RecoveryFileResult("/a.txt", @"D:\a.txt", RecoveryOutcome.Recovered, 10, 0, null, "Wiederhergestellt.") };

        var text = ScanProtocolBuilder.Build(session, [], recovery);

        Assert.Contains("Scanverfahren: Tiefenscan", text);
        Assert.Contains("Status: Abgebrochen", text);
        Assert.Contains("Fortsetzbar: ja, ab Offset 2.000", text);
        Assert.Contains("Erkanntes Dateisystem: keines erkannt (RAW)", text);
        Assert.Contains("Wiederhergestellt  /a.txt -> D:\\a.txt", text);
    }

    [Fact]
    public async Task TextExportContainsTheProtocol()
    {
        var (store, session) = await Prepare();
        var path = Path.Combine(root, "export", "protokoll.txt");

        await SessionExporter.ExportAsync(store, session.Id, path, SessionExportFormat.Text);

        var text = await File.ReadAllTextAsync(path);

        Assert.Contains("RicoRecovery – Scanprotokoll", text);
        Assert.Contains("Nicht lesbarer Sektor", text);
    }

    [Fact]
    public async Task JsonExportIsValidAndContainsSessionAndLog()
    {
        var (store, session) = await Prepare();
        var path = Path.Combine(root, "export", "protokoll.json");

        await SessionExporter.ExportAsync(store, session.Id, path, SessionExportFormat.Json);

        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(path));
        var rootElement = document.RootElement;

        Assert.Equal("SanDisk Ultra USB 3.0", rootElement.GetProperty("Session").GetProperty("SourceName").GetString());
        Assert.Equal("QuickScan", rootElement.GetProperty("Session").GetProperty("Method").GetString());
        Assert.Equal(3, rootElement.GetProperty("Log").GetArrayLength());
    }

    [Fact]
    public async Task CsvExportEscapesQuotesAndHonorsTheLevelFilter()
    {
        var (store, session) = await Prepare();
        var path = Path.Combine(root, "export", "protokoll.csv");

        await SessionExporter.ExportAsync(store, session.Id, path, SessionExportFormat.Csv, LogLevels.Warning);

        var lines = (await File.ReadAllLinesAsync(path)).Select(line => line.TrimStart('\uFEFF')).ToArray();

        Assert.Equal("Zeit;Stufe;Meldung", lines[0]);
        Assert.Equal(3, lines.Length);
        Assert.Contains("\"Fehler\";\"Beschriftung \"\"KAMERA\"\" gelesen\"", lines[2]);
    }

    [Fact]
    public async Task ExportInsideTheSessionFolderIsRefused()
    {
        var (store, session) = await Prepare();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            SessionExporter.ExportAsync(store, session.Id, Path.Combine(store.SessionDirectory(session.Id), "x.txt"), SessionExportFormat.Text));
    }

    [Fact]
    public async Task ExportOfAnUnknownSessionThrows()
    {
        var store = new SessionStore(Path.Combine(root, "store"));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            SessionExporter.ExportAsync(store, Guid.NewGuid(), Path.Combine(root, "x.txt"), SessionExportFormat.Text));
    }

    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, true);
        }
    }

    private async Task<(SessionStore Store, ScanSession Session)> Prepare()
    {
        var store = new SessionStore(Path.Combine(root, "store"));
        var session = store.Save(Session());

        using var logger = new JsonLinesScanLogger(store.LogPath(session.Id));

        foreach (var entry in Log())
        {
            await logger.WriteAsync(entry);
        }

        return (store, session);
    }

    private static List<ScanLogEntry> Log()
    {
        var start = new DateTimeOffset(2026, 11, 24, 14, 41, 7, TimeSpan.Zero);

        return
        [
            new ScanLogEntry(start, LogLevels.Info, "Schnellscan gestartet."),
            new ScanLogEntry(start.AddMinutes(8), LogLevels.Warning, "Nicht lesbarer Sektor bei 26843545600, Bereich übersprungen."),
            new ScanLogEntry(start.AddMinutes(9), LogLevels.Error, "Beschriftung \"KAMERA\" gelesen")
        ];
    }

    private static ScanSession Session() =>
        ScanSession.Start(ScanMethod.QuickScan, "SanDisk Ultra USB 3.0", "disk:2", 64_023_257_088, 512) with
        {
            Created = new DateTimeOffset(2026, 11, 24, 14, 41, 7, TimeSpan.Zero),
            Status = SessionStatus.Completed,
            PartitionScheme = "Mbr",
            Progress = 1.0,
            FilesFound = 12480,
            DeletedFound = 3912,
            BadSectors = 2,
            RecoveredFiles = 146,
            ErrorCount = 1,
            Volumes = [new SessionVolume(0, 1_048_576, 64_022_208_512, FileSystemType.Fat32, "KAMERA", 32768, null)]
        };
}
