using PriceTime.MatchingEngine.Domain.Entities;
using PriceTime.MatchingEngine.Domain.Enums;
using PriceTime.Messaging.Contracts;

namespace PriceTime.Messaging.Processing;

internal static class OrderMessageMapper
{
    public static Order ToDomainOrder(SubmitOrderMessage message)
    {
        var side = OrderSide.FromName(message.Side);
        var type = OrderType.FromName(message.Type);
        return new Order(message.OrderId, side, type, message.Price, message.Quantity, message.Timestamp);
    }

    public static InstrumentId ToInstrumentId(string instrument) => new(instrument);
}
