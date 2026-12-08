using RicoRecovery.Storage;
using Xunit;

namespace RicoRecovery.Tests;

public sealed class WindowsDiskTopologyTests
{
    [Fact]
    public void AdministratorCheckDoesNotThrow()
    {
        var topology = new WindowsDiskTopology();
        _ = topology.IsAdministrator;
    }

    [Fact]
    public void SystemDiskQueryDoesNotThrow()
    {
        Assert.NotNull(new WindowsDiskTopology().SystemDiskIndices);
    }

    [Fact]
    public void DiskQueryForTheTempFolderDoesNotThrow()
    {
        Assert.NotNull(new WindowsDiskTopology().DiskIndicesOfPath(Path.GetTempPath()));
    }

    [Fact]
    public void LocalTempFolderResolvesToAtLeastOnePhysicalDisk()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var root = Path.GetPathRoot(Path.GetFullPath(Path.GetTempPath()));
        if (root is null || root.Length < 2 || root[1] != ':')
        {
            return;
        }

        Assert.NotEmpty(new WindowsDiskTopology().DiskIndicesOfPath(Path.GetTempPath()));
    }

    [Fact]
    public void FreeSpaceOfTheTempFolderIsPositive()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var free = new WindowsDiskTopology().FreeBytes(Path.GetTempPath());
        Assert.NotNull(free);
        Assert.True(free > 0);
    }

    [Fact]
    public void BlankPathsAreRejected()
    {
        var topology = new WindowsDiskTopology();
        Assert.Throws<ArgumentException>(() => topology.DiskIndicesOfPath(" "));
        Assert.Throws<ArgumentException>(() => topology.FreeBytes(" "));
    }
}
