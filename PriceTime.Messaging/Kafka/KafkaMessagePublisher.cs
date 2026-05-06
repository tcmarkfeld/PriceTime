using Confluent.Kafka;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PriceTime.Messaging.Configuration;
using PriceTime.Messaging.Contracts;
using System.Text.Json;

namespace PriceTime.Messaging.Kafka;

public sealed class KafkaMessagePublisher : IMessagePublisher, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly KafkaMessagingOptions _options;
    private readonly ILogger<KafkaMessagePublisher> _logger;
    private readonly IProducer<Null, string> _producer;

    public KafkaMessagePublisher(IOptions<KafkaMessagingOptions> options, ILogger<KafkaMessagePublisher> logger)
    {
        _options = options.Value;
        _logger = logger;

        var config = new ProducerConfig
        {
            BootstrapServers = _optionsBootstrap(_options),
            ClientId = _options.ClientId,
            Acks = Acks.All,
            EnableIdempotence = true
        };

        _producer = new ProducerBuilder<Null, string>(config).Build();
    }

    public async Task<bool> PublishTradeExecutedAsync(TradeExecutedMessage message, CancellationToken cancellationToken)
    {
        return await TryPublishAsync(_options.TradeExecutionsTopic, message, cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> PublishOrderUpdatedAsync(OrderUpdatedMessage message, CancellationToken cancellationToken)
    {
        return await TryPublishAsync(_options.OrderUpdatesTopic, message, cancellationToken).ConfigureAwait(false);
    }

    private async Task<bool> TryPublishAsync<T>(string topic, T payload, CancellationToken cancellationToken)
    {
        try
        {
            var body = JsonSerializer.Serialize(payload, JsonOptions);
            await _producer.ProduceAsync(topic, new Message<Null, string> { Value = body }, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Kafka publish failed. topic={Topic}", topic);
            return false;
        }
    }

    public void Dispose()
    {
        _producer.Flush(TimeSpan.FromSeconds(5));
        _producer.Dispose();
    }

    private static string _optionsBootstrap(KafkaMessagingOptions options)
    {
        return string.IsNullOrWhiteSpace(options.BootstrapServers) ? "localhost:9092" : options.BootstrapServers;
    }
}
