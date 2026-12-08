using System.Text.Json.Serialization;

namespace RicoRecovery.Core.Models;

public sealed record ScanSession(
    Guid Id,
    DateTimeOffset Created,
    DateTimeOffset Updated,
    ScanMethod Method,
    SessionStatus Status,
    string SourceName,
    string SourceKey,
    long SourceLength,
    int SectorSize,
    string? PartitionScheme,
    double Progress,
    long FilesFound,
    long DeletedFound,
    long BadSectors,
    long RecoveredFiles,
    int ErrorCount,
    long? RangeStart,
    long? RangeEnd,
    int? Alignment,
    long? Checkpoint,
    string? Summary,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<SessionVolume> Volumes)
{
    [JsonIgnore]
    public bool CanResume =>
        Method == ScanMethod.DeepScan
        && (Status is SessionStatus.Cancelled or SessionStatus.Failed)
        && Checkpoint is { } checkpoint
        && RangeEnd is { } end
        && checkpoint < end;

    public static ScanSession Start(ScanMethod method, string sourceName, string sourceKey, long sourceLength, int sectorSize)
    {
        var now = DateTimeOffset.Now;

        return new ScanSession(
            Id: Guid.NewGuid(),
            Created: now,
            Updated: now,
            Method: method,
            Status: SessionStatus.Running,
            SourceName: sourceName,
            SourceKey: sourceKey,
            SourceLength: sourceLength,
            SectorSize: sectorSize,
            PartitionScheme: null,
            Progress: 0,
            FilesFound: 0,
            DeletedFound: 0,
            BadSectors: 0,
            RecoveredFiles: 0,
            ErrorCount: 0,
            RangeStart: null,
            RangeEnd: null,
            Alignment: null,
            Checkpoint: null,
            Summary: null,
            Warnings: [],
            Volumes: []);
    }
}
