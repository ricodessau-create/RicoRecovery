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

public sealed class ExtRealImageTests(ITestOutputHelper output) : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private readonly string root = Path.Combine(Path.GetTempPath(), "ricorecovery-ext-" + Guid.NewGuid().ToString("N"));

    [IntegrationFact]
    public async Task FilesOnMke2fsImagesAreFoundAndRecoveredIdentically()
    {
        var directory = Environment.GetEnvironmentVariable(IntegrationFactAttribute.Variable)!;
        var manifestPath = Path.Combine(directory, "manifest-ext.json");

        Assert.True(File.Exists(manifestPath), "Manifest fehlt: " + manifestPath);

        var manifest = JsonSerializer.Deserialize<List<ManifestEntry>>(await File.ReadAllTextAsync(manifestPath), JsonOptions)!;
        var problems = new List<string>();

        foreach (var group in manifest.GroupBy(entry => entry.Fs))
        {
            var imagePath = Path.Combine(directory, $"test-{group.Key}.img");

            Assert.True(File.Exists(imagePath), "Testabbild fehlt: " + imagePath);

            using var source = new ImageFileBlockSource(imagePath);
            var scan = await new QuickScanner(DefaultFileSystems.CreateRegistry()).ScanAsync(source);
            var files = scan.Items.Where(item => !item.Entry.IsDirectory).Select(item => item.Entry).ToList();

            output.WriteLine($"[{group.Key}] {scan.Volumes.Count} Volume(s), {files.Count} Datei-Einträge, Warnungen: {string.Join(" | ", scan.Warnings)}");

            foreach (var entry in files)
            {
                output.WriteLine($"[{group.Key}]   {(entry.IsDeleted ? "gelöscht" : "aktiv   ")} {entry.Path} {entry.Size} Bytes");
            }

            var writer = new RecoveryWriter(new SafetyAdvisor(new FakeDiskTopology()));
            var options = new RecoveryOptions(Path.Combine(root, group.Key), true, true, false, true, new[] { 2 }, null, new HashSet<string>());

            foreach (var expected in group)
            {
                var entry = files.FirstOrDefault(candidate => !candidate.IsDeleted && string.Equals(candidate.Path, expected.Path, StringComparison.OrdinalIgnoreCase));

                if (entry is null)
                {
                    problems.Add($"[{group.Key}] {expected.Path} wurde vom Schnellscan nicht gefunden.");
                    continue;
                }

                var report = await writer.RecoverAsync(source, [new RecoveryItem(entry, RecoverabilityEvaluator.Evaluate(entry))], options);
                var result = Assert.Single(report.Files);

                output.WriteLine($"[{group.Key}] {expected.Path}: {result.Outcome} – {result.Message}");

                if (result.Outcome != RecoveryOutcome.Recovered)
                {
                    problems.Add($"[{group.Key}] {expected.Path}: erwartet Recovered, erhalten {result.Outcome} ({result.Message}).");
                }
                else if (!string.Equals(result.Sha256, expected.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    problems.Add($"[{group.Key}] {expected.Path}: Inhalt weicht ab (SHA-256 {result.Sha256} statt {expected.Sha256}).");
                }
            }
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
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
