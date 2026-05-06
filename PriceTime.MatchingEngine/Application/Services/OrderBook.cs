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
    OrderSubmissionResult ProcessWithResult(Order incoming);
}

public sealed class OrderBook : IOrderBook
{
    private readonly object _lock = new();
    private readonly InstrumentConfig? _config;
    private readonly SortedDictionary<decimal, LinkedList<Order>> _bids =
        new(Comparer<decimal>.Create((x, y) => y.CompareTo(x)));
    private readonly SortedDictionary<decimal, LinkedList<Order>> _asks = new();
    private readonly Dictionary<string, OrderIndexEntry> _orderIndex = new(StringComparer.Ordinal);

    public OrderBook(InstrumentConfig? config = null)
    {
        _config = config;
    }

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

            if (!IsQuantityValid(newQuantity))
            {
                return false;
            }

            if (newPrice.HasValue && !IsPriceValidForOrderType(OrderType.Limit, newPrice.Value))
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

    public OrderSubmissionResult ProcessWithResult(Order incoming)
    {
        lock (_lock)
        {
            if (!ValidateIncomingOrder(incoming, out var rejectionReason))
            {
                incoming.TryCancel();
                return new OrderSubmissionResult(false, [], rejectionReason);
            }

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
                if (trades.Count == 0)
                {
                    return new OrderSubmissionResult(false, trades, "NoLiquidity");
                }
            }
            else if (incoming.RemainingQuantity > 0m)
            {
                incoming.TryMarkOpenAfterMatching();
            }

            if (incoming.Type == OrderType.Limit && incoming.RemainingQuantity > 0m)
            {
                AddOrderUnsafe(incoming);
            }

            return new OrderSubmissionResult(true, trades);
        }
    }

    private bool AddOrderUnsafe(Order order)
    {
        if (!ValidateIncomingOrder(order, out _))
        {
            return false;
        }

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
        // Maker/taker model: execution price is set by resting (maker) order.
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

    private bool ValidateIncomingOrder(Order order, out string? rejectionReason)
    {
        rejectionReason = null;

        if (!IsQuantityValid(order.Quantity))
        {
            rejectionReason = "InvalidQuantity";
            return false;
        }

        if (!IsPriceValidForOrderType(order.Type, order.Price))
        {
            rejectionReason = "InvalidPrice";
            return false;
        }

        return true;
    }

    private bool IsPriceValidForOrderType(OrderType type, decimal price)
    {
        if (type == OrderType.Market)
        {
            return true;
        }

        if (price <= 0m)
        {
            return false;
        }

        if (_config is null || _config.TickSize <= 0m)
        {
            return true;
        }

        return IsStepAligned(price, _config.TickSize);
    }

    private bool IsQuantityValid(decimal quantity)
    {
        if (quantity <= 0m)
        {
            return false;
        }

        if (_config is null)
        {
            return true;
        }

        if (_config.MinOrderSize > 0m && quantity < _config.MinOrderSize)
        {
            return false;
        }

        if (_config.LotSize > 0m && !IsStepAligned(quantity, _config.LotSize))
        {
            return false;
        }

        return true;
    }

    private static bool IsStepAligned(decimal value, decimal step)
    {
        if (step <= 0m)
        {
            return true;
        }

        return value % step == 0m;
    }

    private sealed record OrderIndexEntry(OrderSide Side, decimal Price, LinkedListNode<Order> Node);
}
