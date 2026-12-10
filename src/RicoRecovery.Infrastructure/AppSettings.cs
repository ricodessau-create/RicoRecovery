namespace RicoRecovery.Infrastructure;

public sealed record AppSettings(
    int SessionRetentionDays,
    int ImageBlockSizeMiB,
    int ImageMaxRetries,
    bool ImageComputeHash,
    bool ImageVerifyAfterCreate)
{
    public const int MinimumRetentionDays = 7;

    public const int MaximumRetentionDays = 3650;

    public const int MinimumBlockSizeMiB = 1;

    public const int MaximumBlockSizeMiB = 16;

    public const int MaximumRetries = 10;

    public static AppSettings Default { get; } = new(90, 1, 3, true, true);

    public AppSettings Normalize() => new(
        Math.Clamp(SessionRetentionDays, MinimumRetentionDays, MaximumRetentionDays),
        Math.Clamp(ImageBlockSizeMiB, MinimumBlockSizeMiB, MaximumBlockSizeMiB),
        Math.Clamp(ImageMaxRetries, 0, MaximumRetries),
        ImageComputeHash,
        ImageVerifyAfterCreate);
}
