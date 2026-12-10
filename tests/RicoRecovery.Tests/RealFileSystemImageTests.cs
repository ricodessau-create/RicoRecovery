using System.Text.Json;
using RicoRecovery.Core.Evaluation;
using RicoRecovery.Core.Models;
using RicoRecovery.Core.Safety;
using RicoRecovery.FileSystems;
using RicoRecovery.Recovery;
using RicoRecovery.Recovery.Restore;
using RicoRecovery.Storage;
using RicoRecovery.Tests.TestSupport;
using Xunit;
using Xunit.Abstractions;

namespace RicoRecovery.Tests;

public sealed class RealFileSystemImageTests(ITestOutputHelper output) : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private readonly string root = Path.Combine(Path.GetTempPath(), "ricorecovery-real-" + Guid.NewGuid().ToString("N"));

    [IntegrationFact]
    public async Task FilesOnWindowsFormattedImagesAreFoundAndRecoveredIdentically()
    {
        var directory = Environment.GetEnvironmentVariable(IntegrationFactAttribute.Variable)!;
        var manifest = JsonSerializer.Deserialize<List<ManifestEntry>>(
            await File.ReadAllTextAsync(Path.Combine(directory, "manifest.json")),
            JsonOptions)!;
        var problems = new List<string>();

        foreach (var group in manifest.GroupBy(entry => entry.Fs))
        {
            var imagePath = Path.Combine(directory, $"test-{group.Key.ToLowerInvariant()}.vhd");

            Assert.True(File.Exists(imagePath), "Testabbild fehlt: " + imagePath);

            using var source = new ImageFileBlockSource(imagePath);
            var scan = await new QuickScanner(DefaultFileSystems.CreateRegistry()).ScanAsync(source);
            var files = scan.Items.Where(item => !item.Entry.IsDirectory).Select(item => item.Entry).ToList();

            output.WriteLine($"[{group.Key}] Schema {scan.PartitionTable.Scheme}, {scan.Volumes.Count} Volume(s), {files.Count} Datei-Einträge, Warnungen: {string.Join(" | ", scan.Warnings)}");

            foreach (var entry in files)
            {
                output.WriteLine($"[{group.Key}]   {(entry.IsDeleted ? "gelöscht" : "aktiv   ")} {entry.Path} {entry.Size} Bytes");
            }

            var destination = Path.Combine(root, group.Key);
            var writer = new RecoveryWriter(new SafetyAdvisor(new FakeDiskTopology()));
            var options = new RecoveryOptions(destination, true, true, false, true, new[] { 2 }, null, new HashSet<string>());

            foreach (var expected in group)
            {
                var entry = expected.Deleted
                    ? files.FirstOrDefault(candidate => candidate.IsDeleted && candidate.Size == expected.Size)
                    : files.FirstOrDefault(candidate => !candidate.IsDeleted && string.Equals(candidate.Path, expected.Path, StringComparison.OrdinalIgnoreCase));

                if (entry is null)
                {
                    problems.Add($"[{group.Key}] {expected.Path} ({(expected.Deleted ? "gelöscht" : "aktiv")}) wurde vom Schnellscan nicht gefunden.");

                    continue;
                }

                var report = await writer.RecoverAsync(
                    source,
                    [new RecoveryItem(entry, RecoverabilityEvaluator.Evaluate(entry))],
                    options);

                var result = Assert.Single(report.Files);
                output.WriteLine($"[{group.Key}] {expected.Path}: {result.Outcome} – {result.Message}");

                if (expected.Deleted && result.DestinationPath is not null && File.Exists(result.DestinationPath))
                {
                    var data = await File.ReadAllBytesAsync(result.DestinationPath);
                    output.WriteLine($"[{group.Key}] {expected.Path}: {data.Count(value => value == 0)} von {data.Length} Bytes sind Null.");
                }

                var recovered = result.Outcome is RecoveryOutcome.Recovered or RecoveryOutcome.RecoveredWithErrors;
                var hashMatches = string.Equals(result.Sha256, expected.Sha256, StringComparison.OrdinalIgnoreCase);

                if (!expected.Deleted)
                {
                    if (result.Outcome != RecoveryOutcome.Recovered)
                    {
                        problems.Add($"[{group.Key}] {expected.Path}: erwartet Recovered, erhalten {result.Outcome} ({result.Message}).");
                    }
                    else if (!hashMatches)
                    {
                        problems.Add($"[{group.Key}] {expected.Path}: Inhalt weicht ab (SHA-256 {result.Sha256} statt {expected.Sha256}).");
                    }
                }
                else if (result.Outcome == RecoveryOutcome.Recovered)
                {
                    problems.Add($"[{group.Key}] {expected.Path}: gelöschte Datei darf nie ohne Vorbehalt als Recovered gemeldet werden (Hash gleich: {hashMatches}).");
                }
                else if (recovered && !hashMatches)
                {
                    output.WriteLine($"[{group.Key}] {expected.Path}: gelöschte Datei wurde gefunden und mit Vorbehalt gemeldet, der Inhalt ist laut SHA-256 nicht mehr identisch (das Betriebssystem kann freigegebene Cluster nullen).");
                }
                else if (recovered)
                {
                    output.WriteLine($"[{group.Key}] {expected.Path}: gelöschte Datei vollständig und identisch wiederhergestellt.");
                }
            }
        }

        Assert.True(problems.Count == 0, Environment.NewLine + string.Join(Environment.NewLine, problems));
    }

    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, true);
        }
    }

    private sealed record ManifestEntry(string Fs, string Path, long Size, string Sha256, bool Deleted);
}
