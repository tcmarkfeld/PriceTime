using Confluent.Kafka;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PriceTime.Messaging.Configuration;
using PriceTime.Messaging.Processing;
using System.Collections.Concurrent;
using System.Text.Json;

namespace PriceTime.Messaging.Workers;

public abstract class KafkaConsumerWorkerBase<TMessage> : BackgroundService where TMessage : class
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly KafkaMessagingOptions _options;
    private readonly ILogger _logger;

    protected KafkaConsumerWorkerBase(IOptions<KafkaMessagingOptions> options, ILogger logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    protected abstract string Topic { get; }
    protected abstract string GroupId { get; }
    protected abstract int MaxConcurrency { get; }
    protected abstract Task<MessageProcessingResult> HandleAsync(TMessage message, CancellationToken cancellationToken);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var consumerConfig = new ConsumerConfig
        {
            BootstrapServers = _options.BootstrapServers,
            GroupId = GroupId,
            EnableAutoCommit = false,
            EnableAutoOffsetStore = false,
            AutoOffsetReset = AutoOffsetReset.Earliest,
            ClientId = _options.ClientId
        };

        using var consumer = new ConsumerBuilder<Ignore, string>(consumerConfig).Build();
        consumer.Subscribe(Topic);

        var semaphore = new SemaphoreSlim(Math.Max(1, MaxConcurrency), Math.Max(1, MaxConcurrency));
        var inFlight = new ConcurrentDictionary<int, Task>();
        var commitQueue = new ConcurrentQueue<ConsumeResult<Ignore, string>>();
        var sequence = 0;

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                DrainCommits(consumer, commitQueue);

                var consumeResult = consumer.Consume(TimeSpan.FromSeconds(Math.Max(1, _options.PollTimeoutSeconds)));
                if (consumeResult is null)
                {
                    continue;
                }

                await semaphore.WaitAsync(stoppingToken).ConfigureAwait(false);
                var id = Interlocked.Increment(ref sequence);
                var task = ProcessRecordAsync(consumeResult, commitQueue, semaphore, stoppingToken);
                inFlight.TryAdd(id, task);

                _ = task.ContinueWith(_ =>
                {
                    inFlight.TryRemove(id, out Task? removedTask);
                }, CancellationToken.None);
            }
        }
        catch (OperationCanceledException)
        {
            // graceful stop
        }
        finally
        {
            if (inFlight.Count > 0)
            {
                await Task.WhenAll(inFlight.Values).ConfigureAwait(false);
            }

            DrainCommits(consumer, commitQueue);
            consumer.Close();
        }
    }

    private async Task ProcessRecordAsync(
        ConsumeResult<Ignore, string> consumeResult,
        ConcurrentQueue<ConsumeResult<Ignore, string>> commitQueue,
        SemaphoreSlim semaphore,
        CancellationToken cancellationToken)
    {
        try
        {
            if (!TryDeserializePayload(consumeResult.Message.Value, out var message) || message is null)
            {
                _logger.LogWarning("Malformed message payload. topic={Topic} offset={Offset}", Topic, consumeResult.Offset.Value);
                commitQueue.Enqueue(consumeResult);
                return;
            }

            var result = await HandleAsync(message, cancellationToken).ConfigureAwait(false);
            if (result.ShouldCommitOffset)
            {
                commitQueue.Enqueue(consumeResult);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Message processing failed. topic={Topic} offset={Offset}", Topic, consumeResult.Offset.Value);
        }
        finally
        {
            semaphore.Release();
        }
    }

    private void DrainCommits(IConsumer<Ignore, string> consumer, ConcurrentQueue<ConsumeResult<Ignore, string>> commitQueue)
    {
        while (commitQueue.TryDequeue(out var committed))
        {
            try
            {
                consumer.Commit(committed);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Offset commit failed. topic={Topic} partition={Partition} offset={Offset}",
                    committed.Topic, committed.Partition.Value, committed.Offset.Value);
            }
        }
    }

    internal static bool TryDeserializePayload(string payload, out TMessage? message)
    {
        try
        {
            message = JsonSerializer.Deserialize<TMessage>(payload, JsonOptions);
            return message is not null;
        }
        catch (JsonException)
        {
            message = null;
            return false;
        }
    }
}
