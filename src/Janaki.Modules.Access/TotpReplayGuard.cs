using System.Collections.Concurrent;

namespace Janaki.Modules.Access;

internal interface ITotpReplayGuard
{
    bool TryConsume(Guid accountId, string code, long timeStep);
}

internal sealed class InMemoryTotpReplayGuard : ITotpReplayGuard
{
    private readonly ConcurrentDictionary<string, long> _consumed = new(StringComparer.Ordinal);

    public bool TryConsume(Guid accountId, string code, long timeStep) =>
        _consumed.TryAdd($"{accountId:N}:{code}", timeStep);
}
