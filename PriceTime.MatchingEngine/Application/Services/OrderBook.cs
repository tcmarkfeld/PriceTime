using PriceTime.MatchingEngine.Domain.Entities;
using PriceTime.MatchingEngine.Domain.Enums;

namespace PriceTime.MatchingEngine.Application.Services;

public interface IOrderBook
{
    bool AddOrder(Order order);
    bool CancelOrder(string orderId);
    bool ModifyOrder(string orderId, decimal newQuantity, decimal? newPrice = null);
    IReadOnlyList<Order> GetBids();
    IReadOnlyList<Order> GetAsks();
    IReadOnlyList<Trade> Process(Order incoming);
}

public sealed class OrderBook : IOrderBook
{
    private readonly object _lock = new();
    private readonly SortedDictionary<decimal, LinkedList<Order>> _bids =
        new(Comparer<decimal>.Create((x, y) => y.CompareTo(x)));
    private readonly SortedDictionary<decimal, LinkedList<Order>> _asks = new();
    private readonly Dictionary<string, OrderIndexEntry> _orderIndex = new(StringComparer.Ordinal);

    public bool AddOrder(Order order)
    {
        lock (_lock)
        {
            return AddOrderUnsafe(order);
        }
    }

    public bool CancelOrder(string orderId)
    {
        lock (_lock)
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

            RemoveNodeUnsafe(entry);
            return true;
        }
    }

    public bool ModifyOrder(string orderId, decimal newQuantity, decimal? newPrice = null)
    {
        lock (_lock)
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
            if (!currentSide.TryGetValue(entry.Price, out var currentLevel))
            {
                return false;
            }

            currentLevel.Remove(entry.Node);
            RemovePriceLevelIfEmpty(currentSide, entry.Price);

            if (!order.TryReprice(newPrice.Value))
            {
                return false;
            }

            var destinationLevel = GetOrCreateLevel(currentSide, order.Price);
            var newNode = destinationLevel.AddLast(order);
            _orderIndex[order.OrderId] = new OrderIndexEntry(order.Side, order.Price, newNode);
            return true;
        }
    }

    public IReadOnlyList<Order> GetBids()
    {
        lock (_lock)
        {
            return Flatten(_bids);
        }
    }

    public IReadOnlyList<Order> GetAsks()
    {
        lock (_lock)
        {
            return Flatten(_asks);
        }
    }

    public IReadOnlyList<Trade> Process(Order incoming)
    {
        lock (_lock)
        {
            var trades = new List<Trade>();
            while (incoming.RemainingQuantity > 0m)
            {
                var restingEntry = TryGetBestRestingOrderUnsafe(incoming);
                if (restingEntry is null)
                {
                    break;
                }

                var (restingNode, level) = restingEntry.Value;
                var resting = restingNode.Value;

                if (incoming.Type == OrderType.Limit && !IsCrossed(incoming, resting))
                {
                    break;
                }

                var fillQty = Math.Min(incoming.RemainingQuantity, resting.RemainingQuantity);
                if (fillQty <= 0m)
                {
                    break;
                }

                if (!incoming.TryApplyFill(fillQty) || !resting.TryApplyFill(fillQty))
                {
                    throw new InvalidOperationException("Invalid fill state while processing trade.");
                }

                trades.Add(CreateTrade(incoming, resting, fillQty));

                if (resting.Status == OrderStatus.Filled)
                {
                    RemoveRestingOrderUnsafe(level, resting);
                }
            }

            if (incoming.RemainingQuantity > 0m && incoming.Type == OrderType.Market)
            {
                incoming.TryCancel();
            }
            else if (incoming.RemainingQuantity > 0m)
            {
                incoming.TryMarkOpenAfterMatching();
            }

            if (incoming.Type == OrderType.Limit && incoming.RemainingQuantity > 0m)
            {
                AddOrderUnsafe(incoming);
            }

            return trades;
        }
    }

    private bool AddOrderUnsafe(Order order)
    {
        if (order.Type != OrderType.Limit || order.IsTerminal || order.RemainingQuantity <= 0m)
        {
            return false;
        }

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
        var node = queue.AddLast(order);
        _orderIndex.Add(order.OrderId, new OrderIndexEntry(order.Side, order.Price, node));
        return true;
    }

    private static bool IsCrossed(Order incoming, Order resting)
    {
        return incoming.Side == OrderSide.Buy
            ? incoming.Price >= resting.Price
            : incoming.Price <= resting.Price;
    }

    private static Trade CreateTrade(Order incoming, Order resting, decimal fillQty)
    {
        return new Trade
        {
            BuyOrderId = incoming.Side == OrderSide.Buy ? incoming.OrderId : resting.OrderId,
            SellOrderId = incoming.Side == OrderSide.Sell ? incoming.OrderId : resting.OrderId,
            Price = resting.Price,
            Quantity = fillQty,
            Timestamp = DateTime.UtcNow
        };
    }

    private void RemoveRestingOrderUnsafe(LinkedList<Order> level, Order resting)
    {
        if (level.First is null || level.First.Value.OrderId != resting.OrderId)
        {
            throw new InvalidOperationException("Resting order is not at expected FIFO position.");
        }

        level.RemoveFirst();
        _orderIndex.Remove(resting.OrderId);

        if (level.Count == 0)
        {
            var side = SelectSide(resting.Side);
            RemovePriceLevelIfEmpty(side, resting.Price);
        }
    }

    private void RemoveNodeUnsafe(OrderIndexEntry entry)
    {
        var side = SelectSide(entry.Side);
        side[entry.Price].Remove(entry.Node);
        RemovePriceLevelIfEmpty(side, entry.Price);
        _orderIndex.Remove(entry.Node.Value.OrderId);
    }

    private (LinkedListNode<Order> RestingNode, LinkedList<Order> Level)? TryGetBestRestingOrderUnsafe(Order incoming)
    {
        var side = incoming.Side == OrderSide.Buy ? _asks : _bids;
        while (side.Count > 0)
        {
            var best = side.First();
            if (best.Value.First is not null)
            {
                return (best.Value.First, best.Value);
            }

            side.Remove(best.Key);
        }

        return null;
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

    private sealed record OrderIndexEntry(OrderSide Side, decimal Price, LinkedListNode<Order> Node);
}
