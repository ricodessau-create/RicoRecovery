using RicoRecovery.Core.Abstractions;

namespace RicoRecovery.Tests.TestSupport;

internal sealed class FakeDiskTopology : IDiskTopology
{
    public bool IsAdministrator { get; set; } = true;

    public IReadOnlyCollection<int> SystemDiskIndices { get; set; } = [0];

    public Func<string, IReadOnlyCollection<int>> Resolver { get; set; } = _ => [5];

    public long? Free { get; set; } = 1L << 40;

    public IReadOnlyCollection<int> DiskIndicesOfPath(string path) => Resolver(path);

    public long? FreeBytes(string path) => Free;
}
