namespace RicoRecovery.Core.Models;

public sealed record SessionVolume(
    int Index,
    long Offset,
    long Length,
    FileSystemType Type,
    string? Label,
    int ClusterSize,
    string? Note);
