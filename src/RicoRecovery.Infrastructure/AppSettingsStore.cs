using System.Text.Json;

namespace RicoRecovery.Infrastructure;

public sealed class AppSettingsStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private readonly string filePath;

    public AppSettingsStore(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        this.filePath = Path.GetFullPath(filePath);
    }

    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(filePath))
            {
                return AppSettings.Default;
            }

            var json = File.ReadAllText(filePath);

            return (JsonSerializer.Deserialize<AppSettings>(json, Options) ?? AppSettings.Default).Normalize();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return AppSettings.Default;
        }
    }

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var directory = Path.GetDirectoryName(filePath);

        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temporary = filePath + ".tmp";

        File.WriteAllText(temporary, JsonSerializer.Serialize(settings.Normalize(), Options));
        File.Move(temporary, filePath, true);
    }
}
