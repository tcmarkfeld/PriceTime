using Microsoft.Extensions.Logging;
using PriceTime.MatchingEngine.Application.Services;
using PriceTime.Messaging.Contracts;
using PriceTime.Messaging.Kafka;

namespace PriceTime.Messaging.Processing;

public sealed class ModifyOrderProcessor
{
    private readonly IMatchingEngine _engine;
    private readonly IMessagePublisher _publisher;
    private readonly ILogger<ModifyOrderProcessor> _logger;

    public ModifyOrderProcessor(IMatchingEngine engine, IMessagePublisher publisher, ILogger<ModifyOrderProcessor> logger)
    {
        _engine = engine;
        _publisher = publisher;
        _logger = logger;
    }

    public async Task<MessageProcessingResult> ProcessAsync(ModifyOrderMessage message, CancellationToken cancellationToken)
    {
        var instrument = OrderMessageMapper.ToInstrumentId(message.Instrument);
        var modified = _engine.Modify(instrument, message.OrderId, message.NewQuantity, message.NewPrice);

        if (!modified)
        {
            _logger.LogWarning("Modify ignored. orderId={OrderId} instrument={Instrument}", message.OrderId, message.Instrument);
            return MessageProcessingResult.Committed("ModifyRejected");
        }

        var published = await _publisher.PublishOrderUpdatedAsync(
            new OrderUpdatedMessage(message.OrderId, message.Instrument, "New", message.NewQuantity, DateTime.UtcNow),
            cancellationToken).ConfigureAwait(false);

        if (!published)
        {
            return MessageProcessingResult.RetryableFailure("OrderUpdatePublishFailed");
        }

        return MessageProcessingResult.Committed();
    }
}
