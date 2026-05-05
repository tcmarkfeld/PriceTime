namespace PriceTime.MatchingEngine.Domain.Enums;

public sealed class OrderStatus : SmartEnum<OrderStatus>
{
    public static readonly OrderStatus New = new(nameof(New), "New");
    public static readonly OrderStatus PartiallyFilled = new(nameof(PartiallyFilled), "PartiallyFilled");
    public static readonly OrderStatus Filled = new(nameof(Filled), "Filled");
    public static readonly OrderStatus Cancelled = new(nameof(Cancelled), "Cancelled");

    private OrderStatus(string name, string value) : base(name, value)
    {
    }
}
