using System.Buffers.Binary;
using RicoRecovery.Core.Models;
using RicoRecovery.Core.Safety;
using RicoRecovery.FileSystems;
using RicoRecovery.FileSystems.Ntfs;
using RicoRecovery.Infrastructure;
using RicoRecovery.Recovery.Imaging;
using RicoRecovery.Recovery.Partitions;
using RicoRecovery.Recovery.Restore;
using RicoRecovery.Recovery.Sessions;
using RicoRecovery.Tests.TestSupport;
using Xunit;

namespace RicoRecovery.Tests;

public sealed class RobustnessTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "ricorecovery-robust-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task VerificationSucceedsWhenTheSourceStillHasTheBadSector()
    {
        var data = ScanHelper.Pattern(64 * 1024);
        var image = (byte[])data.Clone();
        image.AsSpan(19 * 512, 512).Clear();
        using var source = new FaultyBlockSource(new MemoryBlockSource(data), (19 * 512, 20 * 512));

        var result = await ImageVerifier.CompareAsync(source, new MemoryBlockSource(image), [new BadRange(19 * 512L, 512, 3)]);

        Assert.True(result.Identical);
    }

    [Fact]
    public async Task CarvedRecoveryKeepsTheReadablePartsAroundABadSector()
    {
        var data = ScanHelper.Pattern(16 * 1024);
        using var source = new FaultyBlockSource(new MemoryBlockSource(data), (4 * 512, 5 * 512));
        var destination = Path.Combine(root, "ziel");
        var options = new RecoveryOptions(destination, true, false, false, false, new[] { 2 }, null, new HashSet<string>());
        var file = new StoredCarvedFile(0, data.Length, "PNG", "png", IntegrityStatus.Valid, null);

        var report = await new RecoveryWriter(new SafetyAdvisor(new FakeDiskTopology())).RecoverCarvedAsync(source, [file], options);

        var result = Assert.Single(report.Files);
        Assert.Equal(RecoveryOutcome.RecoveredWithErrors, result.Outcome);
        Assert.Equal(512, result.UnreadableBytes);
        var written = await File.ReadAllBytesAsync(result.DestinationPath!);
        Assert.Equal(data.Length, written.Length);
        Assert.Equal(data.AsSpan(0, 4 * 512).ToArray(), written.AsSpan(0, 4 * 512).ToArray());
        Assert.All(written.AsSpan(4 * 512, 512).ToArray(), value => Assert.Equal(0, value));
    }

    [Fact]
    public async Task LostPartitionSearchContinuesAroundABadSector()
    {
        const int MiB = 1024 * 1024;
        var disk = new byte[12 * MiB];
        new Fat16ImageBuilder().Image.CopyTo(disk, MiB);
        using var source = new FaultyBlockSource(new MemoryBlockSource(disk), (512, 1024));

        var result = await new LostPartitionScanner(DefaultFileSystems.CreateRegistry()).ScanAsync(source);

        Assert.Contains(result.Partitions, partition => partition.StartOffset == MiB);
    }

    [Fact]
    public async Task ImplausibleMftSizeDoesNotKeepTheScanRunning()
    {
        var image = NtfsImageBuilder.CreateSample();
        var clusterSize = BinaryPrimitives.ReadUInt16LittleEndian(image.AsSpan(11)) * image[13];
        var record = (int)BinaryPrimitives.ReadInt64LittleEndian(image.AsSpan(48)) * clusterSize;
        var attribute = record + BinaryPrimitives.ReadUInt16LittleEndian(image.AsSpan(record + 20));

        while (BinaryPrimitives.ReadUInt32LittleEndian(image.AsSpan(attribute)) != 0x80)
        {
            attribute += (int)BinaryPrimitives.ReadUInt32LittleEndian(image.AsSpan(attribute + 4));
        }

        BinaryPrimitives.WriteInt64LittleEndian(image.AsSpan(attribute + 48), 1L << 50);

        var scan = ScanHelper.EnumerateAsync(new NtfsAnalyzer(), image);
        var finished = await Task.WhenAny(scan, Task.Delay(TimeSpan.FromSeconds(30)));

        Assert.Same(scan, finished);
        await scan;
    }

    [Theory]
    [InlineData("CON .txt", "_CON .txt")]
    [InlineData("COM\u00B9", "_COM\u00B9")]
    public void FurtherReservedDeviceNamesAreEscaped(string name, string expected)
    {
        Assert.Equal(expected, RecoveryPathBuilder.SanitizeSegment(name));
    }

    [Fact]
    public async Task CsvExportNeutralizesSpreadsheetFormulas()
    {
        var store = new SessionStore(Path.Combine(root, "store"));
        var session = store.Save(ScanSession.Start(ScanMethod.QuickScan, "Test", "disk:2", 1024, 512));
        using (var logger = new JsonLinesScanLogger(store.LogPath(session.Id)))
        {
            await logger.WriteAsync(new ScanLogEntry(DateTimeOffset.UnixEpoch, LogLevels.Warning, "=1+1"));
        }

        var path = Path.Combine(root, "export.csv");
        await SessionExporter.ExportAsync(store, session.Id, path, SessionExportFormat.Csv);

        Assert.Contains("\"'=1+1\"", await File.ReadAllTextAsync(path));
    }

    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, true);
        }
    }
}
