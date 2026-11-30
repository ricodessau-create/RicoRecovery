using RicoRecovery.Core.Abstractions;

namespace RicoRecovery.Recovery.Restore;

internal sealed class BufferBlockSource(byte[] data) : IBlockSource
{
    public string DisplayName => "Pufferinhalt";

    public long Length => data.Length;

    public int SectorSize => 512;

    public ValueTask<int> ReadAsync(long offset, Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (offset < 0 || offset >= data.Length)
        {
            return ValueTask.FromResult(0);
        }

        var count = (int)Math.Min(buffer.Length, data.Length - offset);
        data.AsMemory((int)offset, count).CopyTo(buffer);

        return ValueTask.FromResult(count);
    }

    public void Dispose()
    {
    }
}
