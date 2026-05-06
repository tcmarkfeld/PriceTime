using Confluent.Kafka;
using Confluent.Kafka.Admin;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PriceTime.Messaging.Configuration;

namespace PriceTime.Messaging.Kafka;

public sealed class KafkaTopicInitializerHostedService : IHostedService
{
    private readonly KafkaMessagingOptions _options;
    private readonly ILogger<KafkaTopicInitializerHostedService> _logger;

    public KafkaTopicInitializerHostedService(IOptions<KafkaMessagingOptions> options, ILogger<KafkaTopicInitializerHostedService> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        using var admin = new AdminClientBuilder(new Dictionary<string, string>
        {
            ["bootstrap.servers"] = _options.BootstrapServers,
            ["client.id"] = _options.ClientId
        }).Build();

        var topics = new[]
        {
            _options.SubmitOrdersTopic,
            _options.CancelOrdersTopic,
            _options.ModifyOrdersTopic,
            _options.TradeExecutionsTopic,
            _options.OrderUpdatesTopic
        };

        try
        {
            await admin.CreateTopicsAsync(topics.Select(topic => new TopicSpecification
            {
                Name = topic,
                NumPartitions = _options.DefaultPartitions,
                ReplicationFactor = _options.DefaultReplicationFactor
            })).ConfigureAwait(false);

            _logger.LogInformation("Kafka topics ensured.");
        }
        catch (CreateTopicsException ex)
        {
            foreach (var result in ex.Results)
            {
                if (result.Error.Code == Confluent.Kafka.ErrorCode.TopicAlreadyExists)
                {
                    continue;
                }

                _logger.LogWarning("Topic ensure warning. topic={Topic} error={Error}", result.Topic, result.Error.Reason);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Kafka topic initialization failed.");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
