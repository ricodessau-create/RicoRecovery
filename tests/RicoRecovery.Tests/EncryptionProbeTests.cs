using RicoRecovery.Storage;
using RicoRecovery.Tests.TestSupport;
using Xunit;

namespace RicoRecovery.Tests;

public sealed class EncryptionProbeTests
{
    private static byte[] ImageWithSignatureAt(int offset, string signature)
    {
        var data = new byte[8192];
        var bytes = System.Text.Encoding.ASCII.GetBytes(signature);

        bytes.CopyTo(data, offset + 3);

        return data;
    }

    [Fact]
    public async Task DetectsBitLockerSignatureAtPartitionStart()
    {
        using var source = new MemoryBlockSource(ImageWithSignatureAt(1024, "-FVE-FS-"));

        Assert.Equal(EncryptionKind.BitLocker, await EncryptionProbe.ProbeAsync(source, 1024));
    }

    [Fact]
    public async Task ReportsNoneForOrdinaryBootSector()
    {
        using var source = new MemoryBlockSource(ImageWithSignatureAt(0, "NTFS    "));

        Assert.Equal(EncryptionKind.None, await EncryptionProbe.ProbeAsync(source, 0));
    }

    [Fact]
    public async Task ReportsNoneForOffsetsOutsideTheSource()
    {
        using var source = new MemoryBlockSource(new byte[1024]);

        Assert.Equal(EncryptionKind.None, await EncryptionProbe.ProbeAsync(source, -512));
        Assert.Equal(EncryptionKind.None, await EncryptionProbe.ProbeAsync(source, 1024));
        Assert.Equal(EncryptionKind.None, await EncryptionProbe.ProbeAsync(source, 800));
    }

    [Fact]
    public async Task ThrowsForMissingSource()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() => EncryptionProbe.ProbeAsync(null!, 0));
    }
}
