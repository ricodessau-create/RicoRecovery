using System.Security.Cryptography;
using RicoRecovery.Core.Abstractions;
using RicoRecovery.Core.Models;
using RicoRecovery.Core.Safety;
using RicoRecovery.FileSystems;
using RicoRecovery.Recovery.Carving;

namespace RicoRecovery.Recovery.Restore;

public sealed class RecoveryWriter(SafetyAdvisor advisor, IScanLogger? logger = null)
{
    public async Task<RecoveryReport> RecoverAsync(
        IBlockSource source,
        IReadOnlyList<RecoveryItem> items,
        RecoveryOptions options,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.DestinationDirectory);

        var results = new List<RecoveryFileResult>();
        var selected = new List<RecoveryItem>();

        foreach (var item in items.Where(candidate => !candidate.Entry.IsDirectory))
        {
            var reason = ExclusionReason(item, options);

            if (reason is null)
            {
                selected.Add(item);
            }
            else
            {
                results.Add(new RecoveryFileResult(item.Entry.Path, null, RecoveryOutcome.SkippedExcluded, 0, 0, null, reason));
            }
        }

        var totalBytes = selected.Sum(item => item.Entry.Size);
        var safety = advisor.EvaluateDestination(options.DestinationDirectory, options.SourceDiskIndices, options.SourcePath, totalBytes);

        if (!safety.CanProceed(options.AcknowledgedCodes))
        {
            var messages = safety.Findings
                .Where(finding => finding.Severity == SafetySeverity.Block
                    || (finding.RequiresAcknowledgement && !options.AcknowledgedCodes.Contains(finding.Code)))
                .Select(finding => finding.Message);

            throw new InvalidOperationException(string.Join(' ', messages));
        }

        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(options.DestinationDirectory));
        Directory.CreateDirectory(root);
        PathSecurity.EnsureNoReparsePoints(root);

        await LogAsync("Info", $"Wiederherstellung gestartet: {selected.Count} Dateien, {totalBytes} Bytes, Ziel {root}.", cancellationToken).ConfigureAwait(false);

        var tracker = new ScanProgressTracker(totalBytes);
        var duplicates = new DuplicateIndex();
        long written = 0;

        foreach (var item in selected)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var result = await WriteOneAsync(source, item.Entry, root, options, duplicates, cancellationToken).ConfigureAwait(false);
            results.Add(result);

            if (result.Outcome is RecoveryOutcome.Recovered or RecoveryOutcome.RecoveredWithErrors)
            {
                written += result.BytesWritten;
                tracker.RegisterFile();
            }

            tracker.Advance(item.Entry.Size);
            progress?.Report(tracker.Snapshot());

            await LogAsync(
                result.Outcome == RecoveryOutcome.Failed ? "Fehler" : result.Outcome == RecoveryOutcome.RecoveredWithErrors ? "Warnung" : "Info",
                $"{result.SourcePath}: {result.Message}",
                cancellationToken).ConfigureAwait(false);
        }

        var recovered = results.Count(result => result.Outcome is RecoveryOutcome.Recovered or RecoveryOutcome.RecoveredWithErrors);
        var failed = results.Count(result => result.Outcome == RecoveryOutcome.Failed);
        var skipped = results.Count(result => result.Outcome is RecoveryOutcome.SkippedDuplicate or RecoveryOutcome.SkippedExcluded);

        await LogAsync("Info", $"Wiederherstellung beendet: {recovered} wiederhergestellt, {failed} fehlgeschlagen, {skipped} übersprungen.", cancellationToken).ConfigureAwait(false);

        return new RecoveryReport(results, written, recovered, failed, skipped);
    }

    public async Task<RecoveryReport> RecoverCarvedAsync(
        IBlockSource source,
        IReadOnlyList<StoredCarvedFile> files,
        RecoveryOptions options,
        CancellationToken cancellationToken = default,
        IProgress<ScanProgress>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.DestinationDirectory);

        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(options.DestinationDirectory));
        var totalBytes = files.Where(file => file.Length > 0 && file.Offset >= 0 && file.Offset <= source.Length - file.Length)
            .Sum(file => file.Length);
        var safety = advisor.EvaluateDestination(root, options.SourceDiskIndices, options.SourcePath, totalBytes);
        if (!safety.CanProceed(options.AcknowledgedCodes))
        {
            var messages = safety.Findings
                .Where(finding => finding.Severity == SafetySeverity.Block
                    || (finding.RequiresAcknowledgement && !options.AcknowledgedCodes.Contains(finding.Code)))
                .Select(finding => finding.Message);
            throw new InvalidOperationException(string.Join(' ', messages));
        }

        Directory.CreateDirectory(root);
        PathSecurity.EnsureNoReparsePoints(root);
        var results = new List<RecoveryFileResult>();
        var seenHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long written = 0;
        var tracker = new ScanProgressTracker(totalBytes);

        foreach (var file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(tracker.Snapshot());
            var sourceName = $"[Tiefenscan] Offset 0x{file.Offset:X}";
            if (file.Length <= 0 || file.Offset < 0 || file.Offset > source.Length - file.Length)
            {
                results.Add(new RecoveryFileResult(sourceName, null, RecoveryOutcome.Failed, 0, 0, null,
                    "Der gespeicherte Fundbereich liegt außerhalb des Quelldatenträgers."));
                continue;
            }

            if (!options.IncludePartiallyDamaged && file.Integrity is IntegrityStatus.Truncated or IntegrityStatus.Damaged or IntegrityStatus.Unverified)
            {
                results.Add(new RecoveryFileResult(sourceName, null, RecoveryOutcome.SkippedExcluded, 0, 0, null,
                    $"Signaturfund mit Integritätsstatus {file.Integrity} wurde entsprechend den Wiederherstellungsoptionen übersprungen."));
                continue;
            }

            var extension = new string(file.Extension.TrimStart('.').Where(char.IsLetterOrDigit).Take(12).ToArray());
            var stem = new string(file.SignatureName.Where(character => char.IsLetterOrDigit(character) || character is '-' or '_').Take(48).ToArray());
            var name = $"{(string.IsNullOrWhiteSpace(stem) ? "Fund" : stem)}_{file.Offset:X}{(extension.Length == 0 ? string.Empty : "." + extension)}";
            var target = MakeUnique(Path.Combine(root, Path.GetFileName(name)));
            var partial = MakeUnique(target + ".partial");

            try
            {
                using var hash = options.ComputeHash ? IncrementalHash.CreateHash(HashAlgorithmName.SHA256) : null;
                long copied = 0;
                long unreadable = 0;
                var buffer = new byte[1 << 20];
                await using (var output = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                    buffer.Length, FileOptions.Asynchronous | FileOptions.SequentialScan))
                {
                    while (copied < file.Length)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var requested = (int)Math.Min(buffer.Length, file.Length - copied);
                        var (read, lost) = await ReadTolerantAsync(source, file.Offset + copied, buffer.AsMemory(0, requested), cancellationToken).ConfigureAwait(false);
                        unreadable += lost;
                        if (read <= 0)
                            throw new EndOfStreamException("Der Quelldatenträger lieferte nicht mehr alle Bytes des Signaturfunds.");
                        await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                        hash?.AppendData(buffer, 0, read);
                        copied += read;
                        tracker.Advance(read);
                        progress?.Report(tracker.Snapshot());
                    }
                    await output.FlushAsync(cancellationToken).ConfigureAwait(false);
                }

                var onDisk = new FileInfo(partial).Length;
                if (onDisk != copied)
                {
                    throw new IOException($"Die geschriebene Datei hat {onDisk} statt der erwarteten {copied} Bytes.");
                }

                var hashText = hash is null ? null : Convert.ToHexString(hash.GetHashAndReset());
                if (options.SkipDuplicates && hashText is not null && !seenHashes.Add(hashText))
                {
                    TryDelete(partial);
                    results.Add(new RecoveryFileResult(sourceName, null, RecoveryOutcome.SkippedDuplicate, 0, 0, hashText,
                        "Inhaltsgleich mit einem zuvor wiederhergestellten Signaturfund, nicht erneut gespeichert."));
                    continue;
                }
                File.Move(partial, target, false);
                results.Add(new RecoveryFileResult(sourceName, target,
                    unreadable == 0 ? RecoveryOutcome.Recovered : RecoveryOutcome.RecoveredWithErrors, copied, unreadable, hashText,
                    unreadable == 0
                        ? $"Signaturfund ({file.Integrity}) als Rohdaten wiederhergestellt."
                        : $"Signaturfund ({file.Integrity}) wiederhergestellt, {unreadable} Bytes waren nicht lesbar und sind mit Nullen gefüllt."));
                written += copied;
            }
            catch (OperationCanceledException)
            {
                TryDelete(partial);
                throw;
            }
            catch (Exception exception)
            {
                TryDelete(partial);
                results.Add(new RecoveryFileResult(sourceName, null, RecoveryOutcome.Failed, 0, 0, null,
                    "Signaturfund konnte nicht geschrieben werden: " + exception.Message));
            }
        }

        var recovered = results.Count(result => result.Outcome is RecoveryOutcome.Recovered or RecoveryOutcome.RecoveredWithErrors);
        var failed = results.Count(result => result.Outcome == RecoveryOutcome.Failed);
        var skipped = results.Count(result => result.Outcome is RecoveryOutcome.SkippedDuplicate or RecoveryOutcome.SkippedExcluded);
        return new RecoveryReport(results, written, recovered, failed, skipped);
    }

    private static async Task<(int Read, int Unreadable)> ReadTolerantAsync(
        IBlockSource source,
        long offset,
        Memory<byte> buffer,
        CancellationToken cancellationToken)
    {
        try
        {
            return (await source.ReadAsync(offset, buffer, cancellationToken).ConfigureAwait(false), 0);
        }
        catch (IOException)
        {
            var lost = 0;
            var sectorSize = Math.Max(512, source.SectorSize);

            for (var position = 0; position < buffer.Length; position += sectorSize)
            {
                var sector = buffer.Slice(position, Math.Min(sectorSize, buffer.Length - position));

                try
                {
                    var total = 0;

                    while (total < sector.Length)
                    {
                        var read = await source.ReadAsync(offset + position + total, sector[total..], cancellationToken).ConfigureAwait(false);

                        if (read <= 0)
                        {
                            throw new EndOfStreamException();
                        }

                        total += read;
                    }
                }
                catch (IOException)
                {
                    sector.Span.Clear();
                    lost += sector.Length;
                }
            }

            return (buffer.Length, lost);
        }
    }

    private static string? ExclusionReason(RecoveryItem item, RecoveryOptions options) => item.Assessment.Status switch
    {
        RecoverabilityStatus.NotReconstructable => "Nicht rekonstruierbar, von der Wiederherstellung ausgeschlossen.",
        RecoverabilityStatus.PartiallyDamaged when !options.IncludePartiallyDamaged => "Teilweise beschädigt, nicht einbezogen.",
        _ => null
    };

    private static async Task<RecoveryFileResult> WriteOneAsync(
        IBlockSource source,
        FileSystemEntry entry,
        string root,
        RecoveryOptions options,
        DuplicateIndex duplicates,
        CancellationToken cancellationToken)
    {
        string target;
        string partial;

        try
        {
            var relative = RecoveryPathBuilder.BuildRelativePath(entry, options.PreserveStructure);
            target = Path.GetFullPath(Path.Combine(root, relative));

            if (!target.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                return Failed(entry, "Der Zielpfad liegt außerhalb des Zielordners.");
            }

            target = MakeUnique(target);
            var targetDirectory = Path.GetDirectoryName(target)!;
            Directory.CreateDirectory(targetDirectory);
            PathSecurity.EnsureNoReparsePoints(targetDirectory);
            partial = MakeUnique(target + ".partial");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return Failed(entry, "Der Zielpfad ist ungültig: " + exception.Message);
        }

        try
        {
            ContentCopyResult copy;
            string? hashText;

            await using (var file = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16, FileOptions.Asynchronous))
            {
                using var hash = options.ComputeHash || options.SkipDuplicates
                    ? IncrementalHash.CreateHash(HashAlgorithmName.SHA256)
                    : null;
                var tee = new TeeHashStream(file, hash);

                copy = await EntryContentReader.CopyToAsync(source, entry, tee, cancellationToken).ConfigureAwait(false);
                await file.FlushAsync(cancellationToken).ConfigureAwait(false);
                hashText = hash is null ? null : Convert.ToHexString(hash.GetHashAndReset());
            }

            var onDisk = new FileInfo(partial).Length;

            if (onDisk != copy.BytesWritten)
            {
                TryDelete(partial);

                return Failed(entry, $"Die geschriebene Datei hat {onDisk} statt der erwarteten {copy.BytesWritten} Bytes und wurde verworfen.");
            }

            if (entry.Modified is { } modified)
            {
                try
                {
                    File.SetLastWriteTimeUtc(partial, modified.UtcDateTime);
                }
                catch (ArgumentOutOfRangeException)
                {
                }
            }

            File.Move(partial, target, false);

            if (options.SkipDuplicates && hashText is not null && entry.Size > 0)
            {
                var existing = duplicates.Register(hashText, target);

                if (existing is not null)
                {
                    TryDelete(target);

                    return new RecoveryFileResult(
                        entry.Path,
                        null,
                        RecoveryOutcome.SkippedDuplicate,
                        0,
                        copy.UnreadableBytes,
                        hashText,
                        $"Inhaltsgleich mit {existing}, nicht erneut gespeichert.");
                }
            }

            var unverifiedDeleted = entry.IsDeleted && entry.Availability != DataAvailability.Allocated;
            var complete = copy.BytesWritten >= entry.Size && copy.UnreadableBytes == 0 && !unverifiedDeleted;
            var message = complete
                ? "Wiederhergestellt."
                : unverifiedDeleted && copy.BytesWritten >= entry.Size && copy.UnreadableBytes == 0
                    ? "Gelöschte Datei kopiert. Der Inhalt kann nicht bestätigt werden, die Cluster können nach dem Löschen überschrieben worden sein."
                : copy.UnreadableBytes > 0
                    ? $"Wiederhergestellt, {copy.UnreadableBytes} Bytes waren nicht lesbar und sind mit Nullen gefüllt."
                    : $"Nur {copy.BytesWritten} von {entry.Size} Bytes standen zur Verfügung.";

            return new RecoveryFileResult(
                entry.Path,
                target,
                complete ? RecoveryOutcome.Recovered : RecoveryOutcome.RecoveredWithErrors,
                copy.BytesWritten,
                copy.UnreadableBytes,
                options.ComputeHash ? hashText : null,
                message);
        }
        catch (OperationCanceledException)
        {
            TryDelete(partial);

            throw;
        }
        catch (Exception exception)
        {
            TryDelete(partial);

            return Failed(entry, "Schreiben fehlgeschlagen: " + exception.Message);
        }
    }

    private static RecoveryFileResult Failed(FileSystemEntry entry, string message) =>
        new(entry.Path, null, RecoveryOutcome.Failed, 0, 0, null, message);

    private static string MakeUnique(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path))
        {
            return path;
        }

        var directory = Path.GetDirectoryName(path)!;
        var stem = Path.GetFileNameWithoutExtension(path);
        var extension = Path.GetExtension(path);

        for (var number = 2; number < 10_000; number++)
        {
            var candidate = Path.Combine(directory, $"{stem} ({number}){extension}");

            if (!File.Exists(candidate) && !Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new IOException("Es wurde kein freier Dateiname gefunden.");
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    private Task LogAsync(string level, string message, CancellationToken cancellationToken) =>
        logger is null
            ? Task.CompletedTask
            : logger.WriteAsync(new ScanLogEntry(DateTimeOffset.Now, level, message), cancellationToken);
}
