using PriceTime.MatchingEngine.Domain.Entities;
using PriceTime.MatchingEngine.Domain.Enums;

namespace PriceTime.MatchingEngine.Application.Services;

public interface IOrderBookService
{
    bool AddOrder(Order order);
    bool CancelOrder(string orderId);
    bool ModifyOrder(string orderId, decimal newQuantity, decimal? newPrice = null);
    IReadOnlyList<Order> GetBids();
    IReadOnlyList<Order> GetAsks();
}

public sealed class OrderBookService : IOrderBookService
{
    private readonly SortedDictionary<decimal, LinkedList<Order>> _bids;
    private readonly SortedDictionary<decimal, LinkedList<Order>> _asks;
    private readonly Dictionary<string, OrderIndexEntry> _orderIndex;

    public OrderBookService()
    {
        _bids = new SortedDictionary<decimal, LinkedList<Order>>(Comparer<decimal>.Create((x, y) => y.CompareTo(x)));
        _asks = new SortedDictionary<decimal, LinkedList<Order>>();
        _orderIndex = new Dictionary<string, OrderIndexEntry>(StringComparer.Ordinal);
    }

    public bool AddOrder(Order order)
    {
        if (_orderIndex.ContainsKey(order.OrderId))
        {
            return false;
        }

        if (order.Status != OrderStatus.New && order.Status != OrderStatus.PartiallyFilled)
        {
            return false;
        }

        var bookSide = SelectSide(order.Side);
        var queue = GetOrCreateLevel(bookSide, order.Price);
        var node = InsertByTime(queue, order);
        _orderIndex.Add(order.OrderId, new OrderIndexEntry(order.Side, order.Price, node));
        return true;
    }

    public bool CancelOrder(string orderId)
    {
        if (!_orderIndex.TryGetValue(orderId, out var entry))
        {
            return false;
        }

        var order = entry.Node.Value;
        if (!order.TryCancel())
        {
            return false;
        }

        RemoveNode(entry);
        return true;
    }

    public bool ModifyOrder(string orderId, decimal newQuantity, decimal? newPrice = null)
    {
        if (!_orderIndex.TryGetValue(orderId, out var entry))
        {
            return false;
        }

        var order = entry.Node.Value;
        if (order.IsTerminal)
        {
            return false;
        }

        if (!order.TryModifyQuantity(newQuantity))
        {
            return false;
        }

        if (!newPrice.HasValue || newPrice.Value == order.Price)
        {
            return true;
        }

        var currentSide = SelectSide(order.Side);
        currentSide[entry.Price].Remove(entry.Node);
        RemovePriceLevelIfEmpty(currentSide, entry.Price);

        if (!order.TryReprice(newPrice.Value))
        {
            return false;
        }

        var destinationLevel = GetOrCreateLevel(currentSide, order.Price);
        var newNode = InsertByTime(destinationLevel, order);
        _orderIndex[order.OrderId] = new OrderIndexEntry(order.Side, order.Price, newNode);
        return true;
    }

    public IReadOnlyList<Order> GetBids() => Flatten(_bids);

    public IReadOnlyList<Order> GetAsks() => Flatten(_asks);

    private void RemoveNode(OrderIndexEntry entry)
    {
        var side = SelectSide(entry.Side);
        side[entry.Price].Remove(entry.Node);
        RemovePriceLevelIfEmpty(side, entry.Price);
        _orderIndex.Remove(entry.Node.Value.OrderId);
    }

    private static List<Order> Flatten(SortedDictionary<decimal, LinkedList<Order>> levels)
    {
        var results = new List<Order>();
        foreach (var level in levels)
        {
            foreach (var order in level.Value)
            {
                results.Add(order);
            }
        }

        return results;
    }

    private static void RemovePriceLevelIfEmpty(SortedDictionary<decimal, LinkedList<Order>> side, decimal price)
    {
        if (side.TryGetValue(price, out var level) && level.Count == 0)
        {
            side.Remove(price);
        }
    }

    private SortedDictionary<decimal, LinkedList<Order>> SelectSide(OrderSide side)
        => side == OrderSide.Buy ? _bids : _asks;

    private static LinkedList<Order> GetOrCreateLevel(SortedDictionary<decimal, LinkedList<Order>> side, decimal price)
    {
        if (!side.TryGetValue(price, out var level))
        {
            level = new LinkedList<Order>();
            side.Add(price, level);
        }

        return level;
    }

    private static LinkedListNode<Order> InsertByTime(LinkedList<Order> level, Order order)
    {
        if (level.Count == 0)
        {
            return level.AddFirst(order);
        }

        var current = level.First;
        while (current is not null && current.Value.Timestamp <= order.Timestamp)
        {
            current = current.Next;
        }

        return current is null ? level.AddLast(order) : level.AddBefore(current, order);
    }

    private sealed record OrderIndexEntry(OrderSide Side, decimal Price, LinkedListNode<Order> Node);
}
