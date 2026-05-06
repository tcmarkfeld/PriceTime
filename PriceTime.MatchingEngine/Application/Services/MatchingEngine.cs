using System.Collections.Concurrent;
using PriceTime.MatchingEngine.Domain.Entities;

namespace PriceTime.MatchingEngine.Application.Services;

public interface IMatchingEngine
{
    OrderSubmissionResult SubmitWithResult(InstrumentId instrument, Order order);
    bool Cancel(InstrumentId instrument, string orderId);
    bool Modify(InstrumentId instrument, string orderId, decimal newQuantity, decimal? newPrice = null);
    IReadOnlyList<Order> GetBids(InstrumentId instrument);
    IReadOnlyList<Order> GetAsks(InstrumentId instrument);
}

public sealed class MatchingEngine : IMatchingEngine
{
    private readonly ConcurrentDictionary<InstrumentId, OrderBook> _books = new();
    private readonly ConcurrentDictionary<InstrumentId, InstrumentConfig> _instrumentConfigs = new();

    public MatchingEngine(IReadOnlyDictionary<InstrumentId, InstrumentConfig>? configs = null)
    {
        if (configs is null)
        {
            return;
        }

        foreach (var kvp in configs)
        {
            _instrumentConfigs.TryAdd(kvp.Key, kvp.Value);
        }
    }

    public OrderSubmissionResult SubmitWithResult(InstrumentId instrument, Order order)
    {
        var book = GetOrCreateBook(instrument);
        return book.ProcessWithResult(order);
    }

    public bool Cancel(InstrumentId instrument, string orderId)
    {
        if (!_books.TryGetValue(instrument, out var book))
        {
            return false;
        }

        return book.CancelOrder(orderId);
    }

    public bool Modify(InstrumentId instrument, string orderId, decimal newQuantity, decimal? newPrice = null)
    {
        if (!_books.TryGetValue(instrument, out var book))
        {
            return false;
        }

        return book.ModifyOrder(orderId, newQuantity, newPrice);
    }

    public IReadOnlyList<Order> GetBids(InstrumentId instrument)
    {
        if (!_books.TryGetValue(instrument, out var book))
        {
            return [];
        }

        return book.GetBids();
    }

    public IReadOnlyList<Order> GetAsks(InstrumentId instrument)
    {
        if (!_books.TryGetValue(instrument, out var book))
        {
            return [];
        }

        return book.GetAsks();
    }

    private OrderBook GetOrCreateBook(InstrumentId instrument)
    {
        return _books.GetOrAdd(instrument, id =>
        {
            _instrumentConfigs.TryGetValue(id, out var config);
            return new OrderBook(config);
        });
    }
}
