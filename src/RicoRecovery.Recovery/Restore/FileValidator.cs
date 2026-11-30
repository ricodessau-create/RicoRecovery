using RicoRecovery.Core.Abstractions;
using RicoRecovery.Core.Models;
using RicoRecovery.Recovery.Carving;
using RicoRecovery.Recovery.Reconstruction;

namespace RicoRecovery.Recovery.Restore;

public sealed class FileValidator
{
    private readonly SignatureMatcher matcher;

    public FileValidator(IReadOnlyList<FileSignature>? signatures = null)
    {
        matcher = new SignatureMatcher(signatures ?? SignatureCatalog.All);
    }

    public async Task<ContentValidation> ValidateAsync(IBlockSource source, FileSystemEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(entry);

        if (entry.IsDirectory || entry.Size <= 0)
        {
            return ContentValidation.NotChecked;
        }

        IBlockSource view;

        if (entry.ResidentData is { Length: > 0 } resident)
        {
            view = new BufferBlockSource(resident);
        }
        else if (entry.DataRuns.Count > 0 && !entry.DataRuns.All(run => run.IsSparse))
        {
            view = new RunBlockSource(source, Trim(entry.DataRuns, entry.Size));
        }
        else
        {
            return ContentValidation.NotChecked;
        }

        using (view)
        {
            var window = await SourceReader.ReadAvailableAsync(view, 0, matcher.WindowBytes, cancellationToken).ConfigureAwait(false);
            var signature = matcher.Match(window);

            if (signature is null || signature.Strategy is ExtentStrategy.Unbounded or ExtentStrategy.Text)
            {
                return ContentValidation.NotChecked;
            }

            var result = await ExtentResolver.ResolveAsync(view, 0, signature, new CarveContext(matcher, 512), cancellationToken).ConfigureAwait(false);

            if (result is null)
            {
                return ContentValidation.NotChecked;
            }

            return result.Integrity switch
            {
                IntegrityStatus.Valid => result.Length == entry.Size ? ContentValidation.Verified : ContentValidation.SizeMismatch,
                IntegrityStatus.Damaged => ContentValidation.Damaged,
                IntegrityStatus.Truncated => ContentValidation.Truncated,
                _ => ContentValidation.NotChecked
            };
        }
    }

    private static List<DataRun> Trim(IReadOnlyList<DataRun> runs, long size)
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
            result.Add(run with { Length = length });
            remaining -= length;
        }

        return result;
    }
}
