using RicoRecovery.Core.Models;

namespace RicoRecovery.Recovery.Sessions;

internal sealed class InlineProgress(Action<ScanProgress> handler) : IProgress<ScanProgress>
{
    public void Report(ScanProgress value) => handler(value);
}
