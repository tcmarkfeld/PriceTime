namespace PriceTime.MatchingEngine.Domain.Entities;

public sealed class Trade
{
    public required string BuyOrderId { get; init; }
    public required string SellOrderId { get; init; }
    public decimal Price { get; init; }
    public decimal Quantity { get; init; }
    public DateTime Timestamp { get; init; }
}
