namespace PriceTime.MatchingEngine.Domain.Enums;

public sealed class OrderType : SmartEnum<OrderType>
{
    public static readonly OrderType Limit = new(nameof(Limit), "Limit");
    public static readonly OrderType Market = new(nameof(Market), "Market");

    private OrderType(string name, string value) : base(name, value)
    {
    }
}
