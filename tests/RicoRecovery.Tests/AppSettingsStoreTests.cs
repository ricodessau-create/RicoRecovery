using RicoRecovery.Infrastructure;
using Xunit;

namespace RicoRecovery.Tests;

public sealed class AppSettingsStoreTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "ricorecovery-settings-" + Guid.NewGuid().ToString("N"));

    private string FilePath => Path.Combine(root, "einstellungen.json");

    [Fact]
    public void MissingFileYieldsDefaults()
    {
        Assert.Equal(AppSettings.Default, new AppSettingsStore(FilePath).Load());
    }

    [Fact]
    public void SavedSettingsAreLoadedAgain()
    {
        var store = new AppSettingsStore(FilePath);
        var settings = new AppSettings(30, 4, 5, false, false);

        store.Save(settings);

        Assert.Equal(settings, new AppSettingsStore(FilePath).Load());
        Assert.False(File.Exists(FilePath + ".tmp"));
    }

    [Fact]
    public void OutOfRangeValuesAreClamped()
    {
        var store = new AppSettingsStore(FilePath);

        store.Save(new AppSettings(1, 999, 99, true, true));

        var loaded = store.Load();

        Assert.Equal(AppSettings.MinimumRetentionDays, loaded.SessionRetentionDays);
        Assert.Equal(AppSettings.MaximumBlockSizeMiB, loaded.ImageBlockSizeMiB);
        Assert.Equal(AppSettings.MaximumRetries, loaded.ImageMaxRetries);
    }

    [Fact]
    public void CorruptFileYieldsDefaults()
    {
        Directory.CreateDirectory(root);
        File.WriteAllText(FilePath, "{ das ist kein JSON");

        Assert.Equal(AppSettings.Default, new AppSettingsStore(FilePath).Load());
    }

    [Fact]
    public void PartialFileIsNormalized()
    {
        Directory.CreateDirectory(root);
        File.WriteAllText(FilePath, "{\"SessionRetentionDays\": 200}");

        var loaded = new AppSettingsStore(FilePath).Load();

        Assert.Equal(200, loaded.SessionRetentionDays);
        Assert.Equal(AppSettings.MinimumBlockSizeMiB, loaded.ImageBlockSizeMiB);
    }

    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, true);
        }
    }
}
