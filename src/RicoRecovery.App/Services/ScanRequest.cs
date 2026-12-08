using RicoRecovery.Core.Models;

namespace RicoRecovery.App.Services;

public sealed record ScanRequest(ScanSource Source, ScanMethod Method, DeepScanOptions? Options);
