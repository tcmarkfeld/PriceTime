using Microsoft.Extensions.Logging.Abstractions;
using PriceTime.MatchingEngine.Application.Services;
using Engine = PriceTime.MatchingEngine.Application.Services.MatchingEngine;
using PriceTime.Messaging.Contracts;
using PriceTime.Messaging.Kafka;
using PriceTime.Messaging.Processing;
using PriceTime.Messaging.Workers;

namespace PriceTime.Messaging.Tests;

public sealed class MessagingProcessorTests
{
    [Fact]
    public async Task SubmitMatch_ShouldPublishTradeAndOrderUpdate()
    {
        var publisher = new FakePublisher();
        var processor = new SubmitOrderProcessor(
            new Engine(),
            publisher,
            new InMemoryOrderIdDeduplicator(),
            new InMemoryPendingCancellationStore(),
            NullLogger<SubmitOrderProcessor>.Instance);

        await processor.ProcessAsync(new SubmitOrderMessage("S1", "BTC/USD", "Sell", "Limit", 100m, 1m, DateTime.UtcNow), CancellationToken.None);

        var result = await processor.ProcessAsync(
            new SubmitOrderMessage("B1", "BTC/USD", "Buy", "Limit", 100m, 1m, DateTime.UtcNow),
            CancellationToken.None);

        Assert.True(result.Success);
        Assert.Single(publisher.Trades);
        Assert.Contains(publisher.OrderUpdates, x => x.OrderId == "B1");
        Assert.Contains(publisher.OrderUpdates, x => x.OrderId == "S1");
    }

    [Fact]
    public async Task DuplicateOrderId_ShouldBeDiscarded()
    {
        var publisher = new FakePublisher();
        var processor = new SubmitOrderProcessor(
            new Engine(),
            publisher,
            new InMemoryOrderIdDeduplicator(),
            new InMemoryPendingCancellationStore(),
            NullLogger<SubmitOrderProcessor>.Instance);

        var first = await processor.ProcessAsync(
            new SubmitOrderMessage("D1", "BTC/USD", "Buy", "Limit", 100m, 1m, DateTime.UtcNow),
            CancellationToken.None);

        var second = await processor.ProcessAsync(
            new SubmitOrderMessage("D1", "BTC/USD", "Buy", "Limit", 100m, 1m, DateTime.UtcNow),
            CancellationToken.None);

        Assert.True(first.Success);
        Assert.True(second.Success);
        Assert.Equal("DuplicateOrderId", second.Reason);
        Assert.Single(publisher.OrderUpdates);
    }

    [Fact]
    public async Task Cancel_ShouldPublishCancelledOrderUpdate()
    {
        var engine = new Engine();
        var publisher = new FakePublisher();
        var pending = new InMemoryPendingCancellationStore();
        var submit = new SubmitOrderProcessor(engine, publisher, new InMemoryOrderIdDeduplicator(), pending, NullLogger<SubmitOrderProcessor>.Instance);
        var cancel = new CancelOrderProcessor(engine, publisher, pending, NullLogger<CancelOrderProcessor>.Instance);

        await submit.ProcessAsync(new SubmitOrderMessage("C1", "BTC/USD", "Buy", "Limit", 100m, 2m, DateTime.UtcNow), CancellationToken.None);

        var result = await cancel.ProcessAsync(new CancelOrderMessage("C1", "BTC/USD"), CancellationToken.None);

        Assert.True(result.Success);
        Assert.Contains(publisher.OrderUpdates, x => x.OrderId == "C1" && x.Status == "Cancelled");
    }

    [Fact]
    public async Task CancelBeforeSubmit_ShouldApplyPendingCancelAndPublishCancelled()
    {
        var engine = new Engine();
        var publisher = new FakePublisher();
        var pending = new InMemoryPendingCancellationStore();
        var submit = new SubmitOrderProcessor(engine, publisher, new InMemoryOrderIdDeduplicator(), pending, NullLogger<SubmitOrderProcessor>.Instance);
        var cancel = new CancelOrderProcessor(engine, publisher, pending, NullLogger<CancelOrderProcessor>.Instance);

        var cancelResult = await cancel.ProcessAsync(new CancelOrderMessage("R1", "BTC/USD"), CancellationToken.None);
        var submitResult = await submit.ProcessAsync(
            new SubmitOrderMessage("R1", "BTC/USD", "Buy", "Limit", 100m, 1m, DateTime.UtcNow),
            CancellationToken.None);

        Assert.True(cancelResult.Success);
        Assert.True(submitResult.Success);
        Assert.Contains(publisher.OrderUpdates, x => x.OrderId == "R1" && x.Status == "Cancelled");
    }

    [Fact]
    public void MalformedPayload_ShouldBeHandledGracefully()
    {
        var ok = KafkaConsumerWorkerBase<SubmitOrderMessage>.TryDeserializePayload("{ malformed", out var message);

        Assert.False(ok);
        Assert.Null(message);
    }

    [Fact]
    public async Task PublishFailure_ShouldNotThrowAndShouldReturnRetryableFailure()
    {
        var publisher = new FakePublisher
        {
            FailTradePublishes = true
        };

        var processor = new SubmitOrderProcessor(
            new Engine(),
            publisher,
            new InMemoryOrderIdDeduplicator(),
            new InMemoryPendingCancellationStore(),
            NullLogger<SubmitOrderProcessor>.Instance);

        await processor.ProcessAsync(new SubmitOrderMessage("S1", "BTC/USD", "Sell", "Limit", 100m, 1m, DateTime.UtcNow), CancellationToken.None);

        var result = await processor.ProcessAsync(
            new SubmitOrderMessage("B1", "BTC/USD", "Buy", "Limit", 100m, 1m, DateTime.UtcNow),
            CancellationToken.None);

        Assert.False(result.Success);
        Assert.False(result.ShouldCommitOffset);
        Assert.Equal("TradePublishFailed", result.Reason);
    }

    private sealed class FakePublisher : IMessagePublisher
    {
        public bool FailTradePublishes { get; init; }
        public bool FailOrderUpdatePublishes { get; init; }
        public List<TradeExecutedMessage> Trades { get; } = [];
        public List<OrderUpdatedMessage> OrderUpdates { get; } = [];

        public Task<bool> PublishTradeExecutedAsync(TradeExecutedMessage message, CancellationToken cancellationToken)
        {
            if (FailTradePublishes)
            {
                return Task.FromResult(false);
            }

            Trades.Add(message);
            return Task.FromResult(true);
        }

        public Task<bool> PublishOrderUpdatedAsync(OrderUpdatedMessage message, CancellationToken cancellationToken)
        {
            if (FailOrderUpdatePublishes)
            {
                return Task.FromResult(false);
            }

            OrderUpdates.Add(message);
            return Task.FromResult(true);
        }
    }
}
