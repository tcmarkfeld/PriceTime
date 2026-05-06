using Microsoft.Extensions.Logging;
using PriceTime.MatchingEngine.Application.Services;
using PriceTime.Messaging.Contracts;
using PriceTime.Messaging.Kafka;

namespace PriceTime.Messaging.Processing;

public sealed class SubmitOrderProcessor
{
    private readonly IMatchingEngine _engine;
    private readonly IMessagePublisher _publisher;
    private readonly IOrderIdDeduplicator _deduplicator;
    private readonly IPendingCancellationStore _pendingCancellationStore;
    private readonly ILogger<SubmitOrderProcessor> _logger;

    public SubmitOrderProcessor(
        IMatchingEngine engine,
        IMessagePublisher publisher,
        IOrderIdDeduplicator deduplicator,
        IPendingCancellationStore pendingCancellationStore,
        ILogger<SubmitOrderProcessor> logger)
    {
        _engine = engine;
        _publisher = publisher;
        _deduplicator = deduplicator;
        _pendingCancellationStore = pendingCancellationStore;
        _logger = logger;
    }

    public async Task<MessageProcessingResult> ProcessAsync(SubmitOrderMessage message, CancellationToken cancellationToken)
    {
        if (!_deduplicator.TryRegister(message.OrderId))
        {
            _logger.LogWarning("Duplicate order submission discarded. orderId={OrderId}", message.OrderId);
            return MessageProcessingResult.Committed("DuplicateOrderId");
        }

        var instrument = OrderMessageMapper.ToInstrumentId(message.Instrument);
        var order = OrderMessageMapper.ToDomainOrder(message);

        var result = _engine.SubmitWithResult(instrument, order);

        if (_pendingCancellationStore.TryConsume(message.Instrument, message.OrderId))
        {
            if (_engine.Cancel(instrument, message.OrderId))
            {
                _logger.LogInformation("Applied pending cancellation. orderId={OrderId} instrument={Instrument}", message.OrderId, message.Instrument);
                result = new(result.Accepted, result.Trades, result.RejectionReason);
            }
        }

        foreach (var trade in result.Trades)
        {
            var published = await _publisher.PublishTradeExecutedAsync(
                new TradeExecutedMessage(
                    TradeId: Guid.NewGuid().ToString("N"),
                    Instrument: message.Instrument,
                    BuyOrderId: trade.BuyOrderId,
                    SellOrderId: trade.SellOrderId,
                    Price: trade.Price,
                    Quantity: trade.Quantity,
                    Timestamp: trade.Timestamp),
                cancellationToken).ConfigureAwait(false);

            if (!published)
            {
                return MessageProcessingResult.RetryableFailure("TradePublishFailed");
            }
        }

        var impactedOrderIds = result.Trades
            .SelectMany(x => new[] { x.BuyOrderId, x.SellOrderId })
            .Distinct(StringComparer.Ordinal)
            .ToHashSet(StringComparer.Ordinal);
        impactedOrderIds.Add(order.OrderId);

        foreach (var orderId in impactedOrderIds)
        {
            (string OrderId, string Status, decimal RemainingQuantity)? snapshot;
            if (string.Equals(orderId, order.OrderId, StringComparison.Ordinal))
            {
                snapshot = (order.OrderId, order.Status.Name, order.RemainingQuantity);
            }
            else
            {
                snapshot = ResolveOrderSnapshot(message.Instrument, orderId);
            }

            if (snapshot is null)
            {
                // Order no longer on book; treat as terminal fill/cancel unknown side.
                snapshot = (OrderId: orderId, Status: "Filled", RemainingQuantity: 0m);
            }

            var orderUpdatedPublished = await _publisher.PublishOrderUpdatedAsync(
                new OrderUpdatedMessage(
                    OrderId: snapshot.Value.OrderId,
                    Instrument: message.Instrument,
                    Status: snapshot.Value.Status,
                    RemainingQuantity: snapshot.Value.RemainingQuantity,
                    Timestamp: DateTime.UtcNow),
                cancellationToken).ConfigureAwait(false);

            if (!orderUpdatedPublished)
            {
                return MessageProcessingResult.RetryableFailure("OrderUpdatePublishFailed");
            }
        }

        return MessageProcessingResult.Committed();
    }

    private (string OrderId, string Status, decimal RemainingQuantity)? ResolveOrderSnapshot(string instrument, string orderId)
    {
        var instrumentId = OrderMessageMapper.ToInstrumentId(instrument);

        var bid = _engine.GetBids(instrumentId).FirstOrDefault(x => x.OrderId == orderId);
        if (bid is not null)
        {
            return (bid.OrderId, bid.Status.Name, bid.RemainingQuantity);
        }

        var ask = _engine.GetAsks(instrumentId).FirstOrDefault(x => x.OrderId == orderId);
        if (ask is not null)
        {
            return (ask.OrderId, ask.Status.Name, ask.RemainingQuantity);
        }

        return null;
    }
}
