using RicoRecovery.Core.Abstractions;

namespace RicoRecovery.Storage;

public enum EncryptionKind
{
    None,
    BitLocker
}

public static class EncryptionProbe
{
    private static readonly byte[] BitLockerSignature = "-FVE-FS-"u8.ToArray();

    public static async Task<EncryptionKind> ProbeAsync(IBlockSource source, long offset, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);

        if (offset < 0 || source.SectorSize < 16 || offset + source.SectorSize > source.Length)
        {
            return EncryptionKind.None;
        }

        var buffer = new byte[source.SectorSize];
        var read = await source.ReadAsync(offset, buffer, cancellationToken).ConfigureAwait(false);

        if (read < 11)
        {
            return EncryptionKind.None;
        }

        return buffer.AsSpan(3, BitLockerSignature.Length).SequenceEqual(BitLockerSignature)
            ? EncryptionKind.BitLocker
            : EncryptionKind.None;
    }
}
