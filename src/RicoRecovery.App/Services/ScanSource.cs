using System.IO;
using RicoRecovery.Core.Abstractions;
using RicoRecovery.Core.Models;
using RicoRecovery.Recovery.Imaging;
using RicoRecovery.Storage;

namespace RicoRecovery.App.Services;

public sealed record ScanSource(
    string DisplayName,
    string Key,
    long Length,
    int SectorSize,
    PhysicalDiskInfo? Disk,
    string? ImagePath)
{
    public bool IsImage => ImagePath is not null;

    public static ScanSource FromDisk(PhysicalDiskInfo disk)
    {
        ArgumentNullException.ThrowIfNull(disk);

        var name = string.IsNullOrWhiteSpace(disk.Model)
            ? $"Datenträger {disk.Index}"
            : $"Datenträger {disk.Index} – {disk.Model}";

        return new ScanSource(name, $"disk:{disk.Index}:{disk.SerialNumber}:{disk.SizeBytes}", disk.SizeBytes, disk.SectorSize, disk, null);
    }

    public static ScanSource FromImage(string path)
    {
        var info = new FileInfo(path);

        return new ScanSource(info.Name, $"image:{info.FullName.ToUpperInvariant()}:{info.Length}", info.Length, 512, null, info.FullName);
    }

    public async Task<IBlockSource> OpenAsync(CancellationToken cancellationToken)
    {
        if (Disk is not null)
        {
            return PhysicalDiskBlockSource.Open(Disk);
        }

        return await ImageOpener.OpenAsync(ImagePath!, cancellationToken).ConfigureAwait(true);
    }
}
