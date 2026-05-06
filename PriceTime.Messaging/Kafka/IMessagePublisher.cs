using PriceTime.Messaging.Contracts;

namespace PriceTime.Messaging.Kafka;

public interface IMessagePublisher
{
    Task<bool> PublishTradeExecutedAsync(TradeExecutedMessage message, CancellationToken cancellationToken);
    Task<bool> PublishOrderUpdatedAsync(OrderUpdatedMessage message, CancellationToken cancellationToken);
}
