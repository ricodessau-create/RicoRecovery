using RicoRecovery.Core.Abstractions;
using RicoRecovery.Core.Models;
using RicoRecovery.FileSystems;
using RicoRecovery.Infrastructure;
using RicoRecovery.Recovery.Carving;
using RicoRecovery.Recovery.Partitions;

namespace RicoRecovery.Recovery.Sessions;

public sealed class ScanSessionRunner
{
    private const int FlushCount = 500;

    private static readonly TimeSpan SaveInterval = TimeSpan.FromSeconds(2);

    private readonly SessionStore store;
    private readonly FileSystemRegistry registry;
    private readonly IReadOnlyList<FileSignature> signatures;

    public ScanSessionRunner(SessionStore store, FileSystemRegistry registry, IReadOnlyList<FileSignature>? signatures = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(registry);

        this.store = store;
        this.registry = registry;
        this.signatures = signatures ?? SignatureCatalog.All;
    }

    public Task<ScanSession> RunQuickScanAsync(
        IBlockSource source,
        string sourceKey,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);

        var session = ScanSession.Start(ScanMethod.QuickScan, source.DisplayName, sourceKey, source.Length, source.SectorSize);

        return ExecuteAsync(
            session,
            async (tracker, logger) =>
            {
                var buffer = new List<ScanItem>();
                var scanner = new QuickScanner(registry, logger);

                var inline = new InlineProgress(report =>
                {
                    tracker.UpdateThrottled(current => current with { Progress = report.Fraction, FilesFound = report.FilesFound });
                    progress?.Report(report);
                });

                try
                {
                    var result = await scanner.ScanAsync(
                        source,
                        async (item, token) =>
                        {
                            buffer.Add(item);

                            if (buffer.Count >= FlushCount)
                            {
                                await FlushItemsAsync(session.Id, buffer).ConfigureAwait(false);
                            }
                        },
                        inline,
                        cancellationToken).ConfigureAwait(false);

                    await FlushItemsAsync(session.Id, buffer).ConfigureAwait(false);

                    tracker.Update(current => current with
                    {
                        PartitionScheme = result.PartitionTable.Scheme.ToString(),
                        FilesFound = result.FilesFound,
                        DeletedFound = result.DeletedFound,
                        Warnings = result.Warnings,
                        Volumes = result.Volumes
                            .Select(volume => new SessionVolume(
                                volume.Index,
                                volume.Offset,
                                volume.Partition?.Length ?? volume.Info.TotalBytes,
                                volume.Info.Type,
                                volume.Info.Label,
                                volume.Info.ClusterSize,
                                volume.Info.Note))
                            .ToList(),
                        Summary = $"{result.FilesFound} Einträge, davon {result.DeletedFound} gelöscht, {result.Volumes.Count} Volume(s)."
                    });
                }
                finally
                {
                    await FlushItemsAsync(session.Id, buffer).ConfigureAwait(false);
                }
            },
            cancellationToken);
    }

    public Task<ScanSession> RunDeepScanAsync(
        IBlockSource source,
        string sourceKey,
        DeepScanOptions? options = null,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);

        var effective = options ?? DeepScanOptions.Whole;
        var alignment = effective.Alignment > 0 ? effective.Alignment : Math.Max(512, source.SectorSize);
        var start = Math.Max(0, effective.StartOffset);
        var available = Math.Max(0, source.Length - start);
        var end = start + Math.Min(effective.Length, available);

        var session = ScanSession.Start(ScanMethod.DeepScan, source.DisplayName, sourceKey, source.Length, source.SectorSize) with
        {
            RangeStart = start,
            RangeEnd = end,
            Alignment = alignment,
            Checkpoint = start
        };

        store.SaveExclusions(session.Id, effective.ExcludedRuns);

        return RunDeepCoreAsync(session, source, start, end, alignment, effective.ExcludedRuns, progress, cancellationToken);
    }

    public Task<ScanSession> ResumeAsync(
        Guid id,
        IBlockSource source,
        string sourceKey,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);

        var session = store.Load(id) ?? throw new InvalidOperationException("Die Sitzung wurde nicht gefunden.");

        if (!session.CanResume)
        {
            throw new InvalidOperationException("Diese Sitzung lässt sich nicht fortsetzen.");
        }

        if (session.SourceLength != source.Length
            || session.SectorSize != source.SectorSize
            || !string.Equals(session.SourceKey, sourceKey, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Der Datenträger stimmt nicht mit der Sitzung überein.");
        }

        return RunDeepCoreAsync(
            session,
            source,
            session.Checkpoint!.Value,
            session.RangeEnd!.Value,
            session.Alignment ?? Math.Max(512, source.SectorSize),
            store.LoadExclusions(id),
            progress,
            cancellationToken);
    }

    public Task<ScanSession> RunPartitionAnalysisAsync(
        IBlockSource source,
        string sourceKey,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);

        var session = ScanSession.Start(ScanMethod.PartitionAnalysis, source.DisplayName, sourceKey, source.Length, source.SectorSize);

        return ExecuteAsync(
            session,
            async (tracker, logger) =>
            {
                var scanner = new LostPartitionScanner(registry, logger);

                var inline = new InlineProgress(report =>
                {
                    tracker.UpdateThrottled(current => current with { Progress = report.Fraction });
                    progress?.Report(report);
                });

                var result = await scanner.ScanAsync(source, inline, cancellationToken).ConfigureAwait(false);

                tracker.Update(current => current with
                {
                    PartitionScheme = result.PartitionTable.Scheme.ToString(),
                    Warnings = result.Warnings,
                    Volumes = result.Partitions
                        .Select((partition, index) => new SessionVolume(index, partition.StartOffset, partition.Length, partition.Type, partition.Label, 0, partition.Note))
                        .ToList(),
                    Summary = $"{result.Partitions.Count} Dateisysteme gefunden, davon {result.Partitions.Count(partition => !partition.IsInPartitionTable)} nicht in der Partitionstabelle."
                });
            },
            cancellationToken);
    }

    public async Task<ScanSession> RecordRecoveryAsync(Guid id, RecoveryReport report, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(report);

        var session = store.Load(id) ?? throw new InvalidOperationException("Die Sitzung wurde nicht gefunden.");

        await store.AppendRecoveryAsync(id, report.Files, cancellationToken).ConfigureAwait(false);

        using var logger = new JsonLinesScanLogger(store.LogPath(id));

        await logger.WriteAsync(
            new ScanLogEntry(
                DateTimeOffset.Now,
                report.Failed > 0 ? LogLevels.Warning : LogLevels.Info,
                $"Wiederherstellung: {report.Recovered} wiederhergestellt, {report.Failed} fehlgeschlagen, {report.Skipped} übersprungen, {report.BytesWritten} Bytes geschrieben."),
            cancellationToken).ConfigureAwait(false);

        return store.Save(session with
        {
            RecoveredFiles = session.RecoveredFiles + report.Recovered,
            ErrorCount = session.ErrorCount + report.Failed
        });
    }

    private Task<ScanSession> RunDeepCoreAsync(
        ScanSession session,
        IBlockSource source,
        long from,
        long end,
        int alignment,
        IReadOnlyList<DataRun> excluded,
        IProgress<ScanProgress>? progress,
        CancellationToken cancellationToken)
    {
        var rangeStart = session.RangeStart ?? 0;
        var rangeEnd = session.RangeEnd ?? end;

        return ExecuteAsync(
            session,
            async (tracker, logger) =>
            {
                var baseCount = await store.CountCarvedAsync(session.Id, CancellationToken.None).ConfigureAwait(false);
                var alignedFrom = AlignUp(from, alignment);
                var options = new DeepScanOptions(from, end - from, alignment, excluded);
                var scanner = new DeepScanner(logger, signatures);

                var inline = new InlineProgress(report =>
                {
                    var checkpoint = alignedFrom + report.BytesProcessed;
                    var span = Math.Max(1, rangeEnd - rangeStart);
                    var done = Math.Min(span, Math.Max(0, checkpoint - rangeStart));

                    tracker.UpdateThrottled(current => current with
                    {
                        Checkpoint = checkpoint,
                        Progress = (double)done / span,
                        FilesFound = baseCount + report.FilesFound
                    });

                    progress?.Report(new ScanProgress(done, span, baseCount + report.FilesFound));
                });

                var result = await scanner.ScanAsync(
                    source,
                    options,
                    (file, token) =>
                    {
                        store.AppendCarved(session.Id, StoredCarvedFile.From(file));

                        return ValueTask.CompletedTask;
                    },
                    inline,
                    cancellationToken).ConfigureAwait(false);

                var total = await store.CountCarvedAsync(session.Id, CancellationToken.None).ConfigureAwait(false);

                tracker.Update(current => current with
                {
                    Checkpoint = rangeEnd,
                    FilesFound = total,
                    BadSectors = current.BadSectors + result.BadSectors,
                    Warnings = current.Warnings.Concat(result.Warnings).ToList(),
                    Summary = $"{total} Dateien gefunden, {result.UnknownCandidates.Count} unbekannte Dateianfänge auffällig."
                });
            },
            cancellationToken);
    }

    private async Task<ScanSession> ExecuteAsync(
        ScanSession initial,
        Func<SessionTracker, IScanLogger, Task> work,
        CancellationToken cancellationToken)
    {
        using var logger = new JsonLinesScanLogger(store.LogPath(initial.Id));
        var tracker = new SessionTracker(store.Save(initial with { Status = SessionStatus.Running }), store);

        try
        {
            await work(tracker, logger).ConfigureAwait(false);

            return tracker.Update(current => current with { Status = SessionStatus.Completed, Progress = 1.0 });
        }
        catch (OperationCanceledException)
        {
            await logger.WriteAsync(
                new ScanLogEntry(DateTimeOffset.Now, LogLevels.Warning, "Scan abgebrochen. Zwischenergebnisse sind gespeichert."),
                CancellationToken.None).ConfigureAwait(false);

            return tracker.Update(current => current with
            {
                Status = SessionStatus.Cancelled,
                Summary = "Der Scan wurde abgebrochen."
            });
        }
        catch (Exception exception)
        {
            await logger.WriteAsync(
                new ScanLogEntry(DateTimeOffset.Now, LogLevels.Error, "Scan fehlgeschlagen: " + exception.Message),
                CancellationToken.None).ConfigureAwait(false);

            return tracker.Update(current => current with
            {
                Status = SessionStatus.Failed,
                ErrorCount = current.ErrorCount + 1,
                Summary = "Der Scan ist fehlgeschlagen: " + exception.Message
            });
        }
    }

    private async Task FlushItemsAsync(Guid id, List<ScanItem> buffer)
    {
        if (buffer.Count == 0)
        {
            return;
        }

        var batch = buffer.ToArray();
        buffer.Clear();

        await store.AppendItemsAsync(id, batch, CancellationToken.None).ConfigureAwait(false);
    }

    private static long AlignUp(long value, int alignment) => (value + alignment - 1) / alignment * alignment;

    private sealed class SessionTracker(ScanSession initial, SessionStore store)
    {
        private DateTimeOffset lastSave = DateTimeOffset.UtcNow;

        public ScanSession Session { get; private set; } = initial;

        public ScanSession Update(Func<ScanSession, ScanSession> change)
        {
            Session = store.Save(change(Session));
            lastSave = DateTimeOffset.UtcNow;

            return Session;
        }

        public void UpdateThrottled(Func<ScanSession, ScanSession> change)
        {
            Session = change(Session);

            if (DateTimeOffset.UtcNow - lastSave >= SaveInterval)
            {
                Session = store.Save(Session);
                lastSave = DateTimeOffset.UtcNow;
            }
        }
    }
}
