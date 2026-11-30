namespace RicoRecovery.Core.Models;

public sealed record PreviewOptions(int MaxBinaryBytes, int MaxTextBytes, int HexBytes)
{
    public static PreviewOptions Default { get; } = new(128 * 1024 * 1024, 256 * 1024, 4096);
}
