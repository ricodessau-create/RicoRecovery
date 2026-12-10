using System.Security.Cryptography;
using RicoRecovery.FileSystems;
using RicoRecovery.Recovery.Sessions;
using RicoRecovery.Storage;
using RicoRecovery.Tests.TestSupport;
using Xunit;

namespace RicoRecovery.Tests;

public sealed class SourceReadOnlyTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "ricorecovery-readonly-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task QuickScanAndDeepScanLeaveTheImageFileUntouched()
    {
        Directory.CreateDirectory(root);

        var builder = new Fat16ImageBuilder();
        builder.SetFat(2, 0xFFFF);
        builder.AddEntry(0, "KEEP.BIN", 0x20, 2, 10, false);
        builder.AddEntry(0, "GONE.BIN", 0x20, 5, 10, true);

        var imagePath = Path.Combine(root, "quelle.img");
        await File.WriteAllBytesAsync(imagePath, builder.Image);
        File.SetLastWriteTimeUtc(imagePath, new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc));

        var before = Snapshot(imagePath);
        var store = new SessionStore(Path.Combine(root, "sitzungen"));
        var runner = new ScanSessionRunner(store, DefaultFileSystems.CreateRegistry());

        using (var source = new ImageFileBlockSource(imagePath))
        {
            await runner.RunQuickScanAsync(source, "image:test");
        }

        using (var source = new ImageFileBlockSource(imagePath))
        {
            await runner.RunDeepScanAsync(source, "image:test");
        }

        Assert.Equal(before, Snapshot(imagePath));
    }

    [Fact]
    public void ImageFileSourceCannotBeOpenedForWriting()
    {
        Directory.CreateDirectory(root);

        var imagePath = Path.Combine(root, "gesperrt.img");
        File.WriteAllBytes(imagePath, new byte[4096]);

        using var source = new ImageFileBlockSource(imagePath);

        Assert.Throws<IOException>(() => new FileStream(imagePath, FileMode.Open, FileAccess.Write, FileShare.ReadWrite));
    }

    private static (string Hash, DateTime LastWriteUtc, long Length) Snapshot(string path)
    {
        var info = new FileInfo(path);

        return (Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))), info.LastWriteTimeUtc, info.Length);
    }

    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, true);
        }
    }
}
