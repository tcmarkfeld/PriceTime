using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PriceTime.Messaging.Configuration;
using PriceTime.Messaging.Contracts;
using PriceTime.Messaging.Processing;

namespace PriceTime.Messaging.Workers;

public sealed class CancelOrderWorker : KafkaConsumerWorkerBase<CancelOrderMessage>
{
    private readonly KafkaMessagingOptions _options;
    private readonly CancelOrderProcessor _processor;

    public CancelOrderWorker(IOptions<KafkaMessagingOptions> options, CancelOrderProcessor processor, ILogger<CancelOrderWorker> logger)
        : base(options, logger)
    {
        _options = options.Value;
        _processor = processor;
    }

    protected override string Topic => _options.CancelOrdersTopic;
    protected override string GroupId => _options.CancelConsumerGroupId;
    protected override int MaxConcurrency => _options.CancelConsumerMaxConcurrency;

    protected override Task<MessageProcessingResult> HandleAsync(CancelOrderMessage message, CancellationToken cancellationToken)
        => _processor.ProcessAsync(message, cancellationToken);
}
