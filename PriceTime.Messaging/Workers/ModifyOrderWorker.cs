using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PriceTime.Messaging.Configuration;
using PriceTime.Messaging.Contracts;
using PriceTime.Messaging.Processing;

namespace PriceTime.Messaging.Workers;

public sealed class ModifyOrderWorker : KafkaConsumerWorkerBase<ModifyOrderMessage>
{
    private readonly KafkaMessagingOptions _options;
    private readonly ModifyOrderProcessor _processor;

    public ModifyOrderWorker(IOptions<KafkaMessagingOptions> options, ModifyOrderProcessor processor, ILogger<ModifyOrderWorker> logger)
        : base(options, logger)
    {
        _options = options.Value;
        _processor = processor;
    }

    protected override string Topic => _options.ModifyOrdersTopic;
    protected override string GroupId => _options.ModifyConsumerGroupId;
    protected override int MaxConcurrency => _options.ModifyConsumerMaxConcurrency;

    protected override Task<MessageProcessingResult> HandleAsync(ModifyOrderMessage message, CancellationToken cancellationToken)
        => _processor.ProcessAsync(message, cancellationToken);
}
