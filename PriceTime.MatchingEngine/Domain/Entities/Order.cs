using PriceTime.MatchingEngine.Domain.Enums;

namespace PriceTime.MatchingEngine.Domain.Entities;

public sealed class Order
{
    public string OrderId { get; }
    public OrderSide Side { get; }
    public OrderType Type { get; }
    public decimal Price { get; private set; }
    public decimal Quantity { get; private set; }
    public decimal RemainingQuantity { get; private set; }
    public DateTime Timestamp { get; private set; }
    public OrderStatus Status { get; private set; }

    public Order(
        string orderId,
        OrderSide side,
        OrderType type,
        decimal price,
        decimal quantity,
        DateTime? timestamp = null)
    {
        if (string.IsNullOrWhiteSpace(orderId))
        {
            throw new ArgumentException("OrderId is required.", nameof(orderId));
        }

        if (quantity < 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity must be >= 0.");
        }

        if (price < 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(price), "Price must be >= 0.");
        }

        OrderId = orderId;
        Side = side;
        Type = type;
        Price = price;
        Quantity = quantity;
        RemainingQuantity = quantity;
        Timestamp = timestamp ?? DateTime.UtcNow;
        Status = OrderStatus.New;
    }

    public bool IsTerminal => Status == OrderStatus.Filled || Status == OrderStatus.Cancelled;

    public bool TryCancel()
    {
        if (IsTerminal)
        {
            return false;
        }

        Status = OrderStatus.Cancelled;
        return true;
    }

    public bool TryModifyQuantity(decimal newQuantity)
    {
        if (IsTerminal || newQuantity < 0m)
        {
            return false;
        }

        var executedQuantity = Quantity - RemainingQuantity;
        if (newQuantity < executedQuantity)
        {
            return false;
        }

        Quantity = newQuantity;
        RemainingQuantity = newQuantity - executedQuantity;
        return true;
    }

    public bool TryReprice(decimal newPrice, DateTime? newTimestamp = null)
    {
        if (IsTerminal || newPrice < 0m)
        {
            return false;
        }

        Price = newPrice;
        Timestamp = newTimestamp ?? DateTime.UtcNow;
        return true;
    }

    public bool TryApplyFill(decimal fillQuantity)
    {
        if (IsTerminal || fillQuantity <= 0m || fillQuantity > RemainingQuantity)
        {
            return false;
        }

        RemainingQuantity -= fillQuantity;
        Status = RemainingQuantity == 0m ? OrderStatus.Filled : OrderStatus.PartiallyFilled;
        return true;
    }

    public bool TryMarkOpenAfterMatching()
    {
        if (IsTerminal)
        {
            return false;
        }

        Status = RemainingQuantity == Quantity ? OrderStatus.New : OrderStatus.PartiallyFilled;
        return true;
    }
}
