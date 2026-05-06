using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PriceTime.Messaging.Configuration;
using PriceTime.Messaging.Contracts;
using PriceTime.Messaging.Processing;

namespace PriceTime.Messaging.Workers;

public sealed class SubmitOrderWorker : KafkaConsumerWorkerBase<SubmitOrderMessage>
{
    private readonly KafkaMessagingOptions _options;
    private readonly SubmitOrderProcessor _processor;

    public SubmitOrderWorker(IOptions<KafkaMessagingOptions> options, SubmitOrderProcessor processor, ILogger<SubmitOrderWorker> logger)
        : base(options, logger)
    {
        _options = options.Value;
        _processor = processor;
    }

    protected override string Topic => _options.SubmitOrdersTopic;
    protected override string GroupId => _options.SubmitConsumerGroupId;
    protected override int MaxConcurrency => _options.SubmitConsumerMaxConcurrency;

    protected override Task<MessageProcessingResult> HandleAsync(SubmitOrderMessage message, CancellationToken cancellationToken)
        => _processor.ProcessAsync(message, cancellationToken);
}
