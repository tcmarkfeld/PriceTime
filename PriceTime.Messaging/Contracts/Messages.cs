namespace PriceTime.Messaging.Contracts;

// Inbound
public sealed record SubmitOrderMessage(string OrderId, string Instrument, string Side, string Type, decimal Price, decimal Quantity, DateTime Timestamp);
public sealed record CancelOrderMessage(string OrderId, string Instrument);
public sealed record ModifyOrderMessage(string OrderId, string Instrument, decimal NewQuantity, decimal? NewPrice);

// Outbound
public sealed record TradeExecutedMessage(string TradeId, string Instrument, string BuyOrderId, string SellOrderId, decimal Price, decimal Quantity, DateTime Timestamp);
public sealed record OrderUpdatedMessage(string OrderId, string Instrument, string Status, decimal RemainingQuantity, DateTime Timestamp);
