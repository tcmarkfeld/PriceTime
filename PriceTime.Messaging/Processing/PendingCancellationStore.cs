using System.Collections.Concurrent;

namespace PriceTime.Messaging.Processing;

public interface IPendingCancellationStore
{
    void Register(string instrument, string orderId);
    bool TryConsume(string instrument, string orderId);
}

public sealed class InMemoryPendingCancellationStore : IPendingCancellationStore
{
    private readonly ConcurrentDictionary<string, byte> _pending = new(StringComparer.Ordinal);

    public void Register(string instrument, string orderId)
    {
        _pending.TryAdd(Key(instrument, orderId), 0);
    }

    public bool TryConsume(string instrument, string orderId)
    {
        return _pending.TryRemove(Key(instrument, orderId), out _);
    }

    private static string Key(string instrument, string orderId) => $"{instrument}::{orderId}";
}
