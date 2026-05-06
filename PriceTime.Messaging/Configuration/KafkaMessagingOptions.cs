namespace PriceTime.Messaging.Configuration;

public sealed class KafkaMessagingOptions
{
    public string BootstrapServers { get; init; } = "localhost:9092";
    public string ClientId { get; init; } = "pricetime-host";
    public string SubmitOrdersTopic { get; init; } = "order-submissions";
    public string CancelOrdersTopic { get; init; } = "order-cancellations";
    public string ModifyOrdersTopic { get; init; } = "order-modifications";
    public string TradeExecutionsTopic { get; init; } = "trade-executions";
    public string OrderUpdatesTopic { get; init; } = "order-updates";
    public int PollTimeoutSeconds { get; init; } = 20;
    public int SubmitConsumerMaxConcurrency { get; init; } = 4;
    public int CancelConsumerMaxConcurrency { get; init; } = 4;
    public int ModifyConsumerMaxConcurrency { get; init; } = 4;
    public int DefaultPartitions { get; init; } = 6;
    public short DefaultReplicationFactor { get; init; } = 1;
    public string SubmitConsumerGroupId { get; init; } = "pricetime-submit";
    public string CancelConsumerGroupId { get; init; } = "pricetime-cancel";
    public string ModifyConsumerGroupId { get; init; } = "pricetime-modify";
}
