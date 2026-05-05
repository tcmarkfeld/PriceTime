namespace PriceTime.MatchingEngine.Domain.Enums;

public sealed class OrderSide : SmartEnum<OrderSide>
{
    public static readonly OrderSide Buy = new(nameof(Buy), "Buy");
    public static readonly OrderSide Sell = new(nameof(Sell), "Sell");

    private OrderSide(string name, string value) : base(name, value)
    {
    }
}
