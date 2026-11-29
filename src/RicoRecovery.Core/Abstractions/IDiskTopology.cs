namespace RicoRecovery.Core.Abstractions;

public interface IDiskTopology
{
    bool IsAdministrator { get; }

    IReadOnlyCollection<int> SystemDiskIndices { get; }

    IReadOnlyCollection<int> DiskIndicesOfPath(string path);

    long? FreeBytes(string path);
}
