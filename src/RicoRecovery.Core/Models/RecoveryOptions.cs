namespace RicoRecovery.Core.Models;

public sealed record RecoveryOptions(
    string DestinationDirectory,
    bool PreserveStructure,
    bool ComputeHash,
    bool SkipDuplicates,
    bool IncludePartiallyDamaged,
    IReadOnlyCollection<int> SourceDiskIndices,
    string? SourcePath,
    IReadOnlySet<string> AcknowledgedCodes);
