using System.Collections.Concurrent;

namespace PriceTime.Messaging.Processing;

public interface IOrderIdDeduplicator
{
    bool TryRegister(string orderId);
}

public sealed class InMemoryOrderIdDeduplicator : IOrderIdDeduplicator
{
    private readonly ConcurrentDictionary<string, byte> _seen = new(StringComparer.Ordinal);

    public bool TryRegister(string orderId) => _seen.TryAdd(orderId, 0);
}
