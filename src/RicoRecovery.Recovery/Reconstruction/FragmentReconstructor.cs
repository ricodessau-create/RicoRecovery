using RicoRecovery.Core.Abstractions;
using RicoRecovery.Core.Models;
using RicoRecovery.Recovery.Carving;

namespace RicoRecovery.Recovery.Reconstruction;

public sealed class FragmentReconstructor
{
    private static readonly HashSet<ExtentStrategy> Supported =
    [
        ExtentStrategy.Png,
        ExtentStrategy.Zip,
        ExtentStrategy.SevenZip,
        ExtentStrategy.Mp4,
        ExtentStrategy.Ogg,
        ExtentStrategy.Gif,
        ExtentStrategy.Jpeg
    ];

    private readonly SignatureMatcher matcher;

    public FragmentReconstructor(IReadOnlyList<FileSignature>? signatures = null)
    {
        matcher = new SignatureMatcher(signatures ?? SignatureCatalog.All);
    }

    public static bool IsSupported(FileSignature signature)
    {
        ArgumentNullException.ThrowIfNull(signature);

        return Supported.Contains(signature.Strategy);
    }

    public Task<ReconstructedFile?> ReconstructAsync(
        IBlockSource source,
        CarvedFile carved,
        ReconstructionOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(carved);

        return ReconstructCoreAsync(source, carved.Offset, carved.Signature, carved.Length, null, options ?? ReconstructionOptions.Default, cancellationToken);
    }

    public Task<ReconstructedFile?> ReconstructAsync(
        IBlockSource source,
        long start,
        FileSignature signature,
        long firstFragmentMax,
        ReconstructionOptions? options = null,
        CancellationToken cancellationToken = default) =>
        ReconstructCoreAsync(source, start, signature, firstFragmentMax, null, options ?? ReconstructionOptions.Default, cancellationToken);

    public async Task<ReconstructedFile?> ReconstructAsync(
        IBlockSource source,
        FileSystemEntry entry,
        ReconstructionOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(entry);

        if (entry.IsDirectory || entry.ResidentData is not null || entry.Size <= 0 || entry.DataRuns.Count == 0)
        {
            return null;
        }

        var effective = options ?? ReconstructionOptions.Default;
        var metadataRuns = TrimRuns(entry.DataRuns, entry.Size);

        // Prefer authoritative filesystem extents over guessing where a second fragment may be.
        // This recovers files fragmented across any number of extents when the filesystem still
        // provides the complete run map.
        if (metadataRuns.Sum(run => run.Length) == entry.Size)
        {
            using var logicalFile = new RunBlockSource(source, metadataRuns);
            var logicalWindow = await SourceReader.ReadAvailableAsync(logicalFile, 0, matcher.WindowBytes, cancellationToken).ConfigureAwait(false);
            var logicalSignature = matcher.Match(logicalWindow);

            if (logicalSignature is not null && IsSupported(logicalSignature))
            {
                var clusterSize = effective.ClusterSize > 0 ? effective.ClusterSize : Math.Max(512, source.SectorSize);
                var validated = await ExtentResolver.ResolveAsync(
                    logicalFile,
                    0,
                    logicalSignature,
                    new CarveContext(matcher, clusterSize),
                    cancellationToken).ConfigureAwait(false);

                if (validated is not null && validated.Integrity == IntegrityStatus.Valid && validated.Length == entry.Size)
                {
                    return new ReconstructedFile(
                        metadataRuns,
                        entry.Size,
                        logicalSignature,
                        validated.Extension ?? logicalSignature.Extension,
                        IntegrityStatus.Valid,
                        ReconstructionMethod.FileSystemRunsValidated,
                        $"Die vollständige Datei wurde anhand von {metadataRuns.Count} Dateisystem-Datenbereichen zusammengesetzt und strukturell validiert.");
                }
            }
        }

        // If deletion destroyed part of the allocation map (for example a freed FAT chain),
        // fall back to the deliberately limited two-fragment heuristic.
        var first = entry.DataRuns[0];
        if (first.IsSparse)
        {
            return null;
        }

        var window = await SourceReader.ReadAvailableAsync(source, first.Offset, matcher.WindowBytes, cancellationToken).ConfigureAwait(false);
        var signature = matcher.Match(window);

        return signature is null
            ? null
            : await ReconstructCoreAsync(
                source,
                first.Offset,
                signature,
                Math.Min(entry.Size, first.Length),
                entry.Size,
                effective,
                cancellationToken).ConfigureAwait(false);
    }

    private async Task<ReconstructedFile?> ReconstructCoreAsync(
        IBlockSource source,
        long start,
        FileSignature signature,
        long firstFragmentMax,
        long? expectedLength,
        ReconstructionOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(signature);

        if (!IsSupported(signature) || start < 0 || start >= source.Length)
        {
            return null;
        }

        var cluster = options.ClusterSize > 0 ? options.ClusterSize : Math.Max(512, source.SectorSize);
        var context = new CarveContext(matcher, cluster);
        var excluded = new ExcludedRanges(options.ExcludedRuns);
        var direct = await ExtentResolver.ResolveAsync(source, start, signature, context, cancellationToken).ConfigureAwait(false);

        if (direct is not null && direct.Integrity == IntegrityStatus.Valid && (expectedLength is null || direct.Length == expectedLength))
        {
            return new ReconstructedFile(
                [new DataRun(start, direct.Length, false)],
                direct.Length,
                signature,
                direct.Extension ?? signature.Extension,
                IntegrityStatus.Valid,
                ReconstructionMethod.ContiguousValidated,
                "Die Datei liegt zusammenhängend vor und ist vollständig validiert.");
        }

        var available = source.Length - start;
        var longest = AlignDown(Math.Min(firstFragmentMax, available), cluster);
        var attempts = 0;
        var candidates = 0;

        for (var first = longest; first >= cluster && candidates < options.MaxBreakCandidates; first -= cluster, candidates++)
        {
            for (var gap = 1; gap <= options.MaxGapClusters; gap++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (attempts++ >= options.MaxAttempts)
                {
                    return null;
                }

                var secondStart = start + first + (long)gap * cluster;

                if (secondStart >= source.Length)
                {
                    break;
                }

                if (excluded.NextFree(secondStart) > secondStart)
                {
                    continue;
                }

                var secondLength = Math.Min(source.Length - secondStart, signature.MaxSize);

                using var assembled = new RunBlockSource(
                    source,
                    [new DataRun(start, first, false), new DataRun(secondStart, secondLength, false)]);

                var result = await ExtentResolver.ResolveAsync(assembled, 0, signature, context, cancellationToken).ConfigureAwait(false);

                if (result is null || result.Integrity != IntegrityStatus.Valid || result.Length <= first || result.Length > first + secondLength)
                {
                    continue;
                }

                if (expectedLength is not null && result.Length != expectedLength)
                {
                    continue;
                }

                return new ReconstructedFile(
                    [new DataRun(start, first, false), new DataRun(secondStart, result.Length - first, false)],
                    result.Length,
                    signature,
                    result.Extension ?? signature.Extension,
                    signature.Strategy == ExtentStrategy.Jpeg ? IntegrityStatus.Plausible : IntegrityStatus.Valid,
                    ReconstructionMethod.BifragmentGap,
                    BuildNote(signature, gap));
            }
        }

        return null;
    }

    private static List<DataRun> TrimRuns(IReadOnlyList<DataRun> runs, long size)
    {
        var result = new List<DataRun>();
        var remaining = size;

        foreach (var run in runs)
        {
            if (remaining <= 0)
            {
                break;
            }

            var length = Math.Min(run.Length, remaining);
            if (length > 0)
            {
                result.Add(run with { Length = length });
                remaining -= length;
            }
        }

        return result;
    }

    private static string BuildNote(FileSignature signature, int gap)
    {
        var note = $"Aus zwei Fragmenten zusammengesetzt, Lücke von {gap} Cluster.";

        return signature.Strategy == ExtentStrategy.Jpeg
            ? note + " Die Fragmentierung wurde nur anhand der Markerstruktur geprüft."
            : note;
    }

    private static long AlignDown(long value, int alignment) => value / alignment * alignment;
}
