using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using RicoRecovery.Core.Models;

namespace RicoRecovery.Recovery.Sessions;

public sealed class SessionStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { Converters = { new JsonStringEnumConverter() } };

    private readonly string root;
    private readonly object saveLock = new();
    private readonly SemaphoreSlim appendGate = new(1, 1);

    public SessionStore(string rootDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootDirectory);

        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootDirectory));
        Directory.CreateDirectory(root);
    }

    public string RootDirectory => root;

    public string SessionDirectory(Guid id) => Path.Combine(root, id.ToString("N"));

    public string SessionFile(Guid id) => Path.Combine(SessionDirectory(id), "sitzung.json");

    public string ItemsPath(Guid id) => Path.Combine(SessionDirectory(id), "eintraege.jsonl");

    public string CarvedPath(Guid id) => Path.Combine(SessionDirectory(id), "funde.jsonl");

    public string RecoveryPath(Guid id) => Path.Combine(SessionDirectory(id), "wiederherstellung.jsonl");

    public string LogPath(Guid id) => Path.Combine(SessionDirectory(id), "protokoll.jsonl");

    public string ExclusionsPath(Guid id) => Path.Combine(SessionDirectory(id), "ausschluesse.json");

    public ScanSession Save(ScanSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        var stamped = session with { Updated = DateTimeOffset.Now };
        var path = SessionFile(stamped.Id);

        lock (saveLock)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);

            var temporary = path + ".tmp";

            File.WriteAllText(temporary, JsonSerializer.Serialize(stamped, JsonOptions));
            File.Move(temporary, path, true);
        }

        return stamped;
    }

    public ScanSession? Load(Guid id)
    {
        var path = SessionFile(id);

        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<ScanSession>(File.ReadAllText(path), JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    public IReadOnlyList<ScanSession> List()
    {
        var sessions = new List<ScanSession>();

        foreach (var directory in Directory.EnumerateDirectories(root))
        {
            if (!Guid.TryParseExact(Path.GetFileName(directory), "N", out var id))
            {
                continue;
            }

            var session = Load(id);

            if (session is not null)
            {
                sessions.Add(session);
            }
        }

        return sessions.OrderByDescending(session => session.Created).ToList();
    }

    public void Delete(Guid id)
    {
        var directory = SessionDirectory(id);

        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, true);
        }
    }

    public IReadOnlyList<ScanSession> MarkInterrupted()
    {
        var changed = new List<ScanSession>();

        foreach (var session in List().Where(candidate => candidate.Status == SessionStatus.Running))
        {
            changed.Add(Save(session with
            {
                Status = SessionStatus.Cancelled,
                Summary = "Unterbrochen: Das Programm wurde beendet, bevor der Scan abgeschlossen war."
            }));
        }

        return changed;
    }

    public int PurgeOlderThan(DateTimeOffset cutoff)
    {
        var removed = 0;

        foreach (var session in List().Where(candidate => candidate.Status != SessionStatus.Running && candidate.Updated < cutoff))
        {
            Delete(session.Id);
            removed++;
        }

        return removed;
    }

    public void SaveExclusions(Guid id, IReadOnlyList<DataRun> runs)
    {
        ArgumentNullException.ThrowIfNull(runs);

        Directory.CreateDirectory(SessionDirectory(id));
        File.WriteAllText(ExclusionsPath(id), JsonSerializer.Serialize(runs, JsonOptions));
    }

    public IReadOnlyList<DataRun> LoadExclusions(Guid id)
    {
        var path = ExclusionsPath(id);

        if (!File.Exists(path))
        {
            return Array.Empty<DataRun>();
        }

        try
        {
            return JsonSerializer.Deserialize<List<DataRun>>(File.ReadAllText(path), JsonOptions) ?? new List<DataRun>();
        }
        catch (JsonException)
        {
            return Array.Empty<DataRun>();
        }
    }

    public async Task AppendItemsAsync(Guid id, IReadOnlyList<ScanItem> items, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(items);

        if (items.Count == 0)
        {
            return;
        }

        await AppendLinesAsync(ItemsPath(id), id, items.Select(item => JsonSerializer.Serialize(item, JsonOptions)), cancellationToken).ConfigureAwait(false);
    }

    public void AppendCarved(Guid id, StoredCarvedFile file)
    {
        ArgumentNullException.ThrowIfNull(file);

        Directory.CreateDirectory(SessionDirectory(id));
        File.AppendAllText(CarvedPath(id), JsonSerializer.Serialize(file, JsonOptions) + Environment.NewLine);
    }

    public async Task AppendRecoveryAsync(Guid id, IReadOnlyList<RecoveryFileResult> results, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(results);

        if (results.Count == 0)
        {
            return;
        }

        await AppendLinesAsync(RecoveryPath(id), id, results.Select(result => JsonSerializer.Serialize(result, JsonOptions)), cancellationToken).ConfigureAwait(false);
    }

    public IAsyncEnumerable<ScanItem> ReadItemsAsync(Guid id, CancellationToken cancellationToken = default) =>
        ReadLinesAsync<ScanItem>(ItemsPath(id), cancellationToken);

    public async IAsyncEnumerable<StoredCarvedFile> ReadCarvedAsync(Guid id, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var seen = new HashSet<long>();

        await foreach (var file in ReadLinesAsync<StoredCarvedFile>(CarvedPath(id), cancellationToken).ConfigureAwait(false))
        {
            if (seen.Add(file.Offset))
            {
                yield return file;
            }
        }
    }

    public async Task<int> CountCarvedAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var count = 0;

        await foreach (var _ in ReadCarvedAsync(id, cancellationToken).ConfigureAwait(false))
        {
            count++;
        }

        return count;
    }

    public IAsyncEnumerable<RecoveryFileResult> ReadRecoveryAsync(Guid id, CancellationToken cancellationToken = default) =>
        ReadLinesAsync<RecoveryFileResult>(RecoveryPath(id), cancellationToken);

    public async Task<IReadOnlyList<ScanLogEntry>> ReadLogAsync(Guid id, string? minimumLevel = null, CancellationToken cancellationToken = default)
    {
        var minimum = minimumLevel is null ? 0 : LogLevels.Rank(minimumLevel);
        var entries = new List<ScanLogEntry>();

        await foreach (var entry in ReadLinesAsync<ScanLogEntry>(LogPath(id), cancellationToken).ConfigureAwait(false))
        {
            if (LogLevels.Rank(entry.Level) >= minimum)
            {
                entries.Add(entry);
            }
        }

        return entries;
    }

    private async Task AppendLinesAsync(string path, Guid id, IEnumerable<string> lines, CancellationToken cancellationToken)
    {
        await appendGate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            Directory.CreateDirectory(SessionDirectory(id));
            await File.AppendAllLinesAsync(path, lines, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            appendGate.Release();
        }
    }

    private static async IAsyncEnumerable<T> ReadLinesAsync<T>(string path, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
        {
            yield break;
        }

        await foreach (var line in File.ReadLinesAsync(path, cancellationToken).ConfigureAwait(false))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            T? value;

            try
            {
                value = JsonSerializer.Deserialize<T>(line, JsonOptions);
            }
            catch (JsonException)
            {
                continue;
            }

            if (value is not null)
            {
                yield return value;
            }
        }
    }
}
