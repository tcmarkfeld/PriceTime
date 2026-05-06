using Microsoft.Extensions.Logging;
using PriceTime.MatchingEngine.Application.Services;
using PriceTime.Messaging.Contracts;
using PriceTime.Messaging.Kafka;

namespace PriceTime.Messaging.Processing;

public sealed class CancelOrderProcessor
{
    private readonly IMatchingEngine _engine;
    private readonly IMessagePublisher _publisher;
    private readonly IPendingCancellationStore _pendingCancellationStore;
    private readonly ILogger<CancelOrderProcessor> _logger;

    public CancelOrderProcessor(
        IMatchingEngine engine,
        IMessagePublisher publisher,
        IPendingCancellationStore pendingCancellationStore,
        ILogger<CancelOrderProcessor> logger)
    {
        _engine = engine;
        _publisher = publisher;
        _pendingCancellationStore = pendingCancellationStore;
        _logger = logger;
    }

    public async Task<MessageProcessingResult> ProcessAsync(CancelOrderMessage message, CancellationToken cancellationToken)
    {
        var instrument = OrderMessageMapper.ToInstrumentId(message.Instrument);
        var cancelled = _engine.Cancel(instrument, message.OrderId);

        if (!cancelled)
        {
            _pendingCancellationStore.Register(message.Instrument, message.OrderId);
            _logger.LogInformation("Cancel pending registered. orderId={OrderId} instrument={Instrument}", message.OrderId, message.Instrument);
            return MessageProcessingResult.Committed("CancelPending");
        }

        var published = await _publisher.PublishOrderUpdatedAsync(
            new OrderUpdatedMessage(message.OrderId, message.Instrument, "Cancelled", 0m, DateTime.UtcNow),
            cancellationToken).ConfigureAwait(false);

        if (!published)
        {
            return MessageProcessingResult.RetryableFailure("OrderUpdatePublishFailed");
        }

        return MessageProcessingResult.Committed();
    }
}
