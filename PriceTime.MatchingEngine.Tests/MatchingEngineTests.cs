using PriceTime.MatchingEngine.Application.Services;
using Engine = PriceTime.MatchingEngine.Application.Services.MatchingEngine;
using PriceTime.MatchingEngine.Domain.Entities;
using PriceTime.MatchingEngine.Domain.Enums;

namespace PriceTime.MatchingEngine.Tests;

public sealed class MatchingEngineTests
{
    [Fact]
    public void SubmitWithResult_ShouldIsolateBooksPerInstrument()
    {
        var engine = new Engine();
        var btc = new InstrumentId("BTC/USD");
        var eth = new InstrumentId("ETH/USD");

        _ = engine.SubmitWithResult(btc, NewLimitOrder("B1", OrderSide.Buy, 100m, 1m));
        _ = engine.SubmitWithResult(eth, NewLimitOrder("S1", OrderSide.Sell, 200m, 1m));

        Assert.Single(engine.GetBids(btc));
        Assert.Empty(engine.GetAsks(btc));
        Assert.Single(engine.GetAsks(eth));
        Assert.Empty(engine.GetBids(eth));
    }

    [Fact]
    public void SubmitWithResult_ShouldNotCrossMatchAcrossInstruments()
    {
        var engine = new Engine();
        var btc = new InstrumentId("BTC/USD");
        var eth = new InstrumentId("ETH/USD");

        _ = engine.SubmitWithResult(btc, NewLimitOrder("S1", OrderSide.Sell, 100m, 1m));
        var trades = engine.SubmitWithResult(eth, NewLimitOrder("B1", OrderSide.Buy, 200m, 1m)).Trades;

        Assert.Empty(trades);
        Assert.Single(engine.GetAsks(btc));
        Assert.Single(engine.GetBids(eth));
    }

    [Fact]
    public void SubmitWithResult_ShouldBeThreadSafeForSameInstrument()
    {
        var engine = new Engine();
        var btc = new InstrumentId("BTC/USD");
        var orderCount = 200;

        Parallel.For(0, orderCount, i =>
        {
            _ = engine.SubmitWithResult(btc, NewLimitOrder($"B{i}", OrderSide.Buy, 100m, 1m));
        });

        Assert.Equal(orderCount, engine.GetBids(btc).Count);
    }

    [Fact]
    public void SubmitWithResult_ShouldBeThreadSafeAcrossDifferentInstruments()
    {
        var engine = new Engine();
        var btc = new InstrumentId("BTC/USD");
        var eth = new InstrumentId("ETH/USD");
        var countPerBook = 100;

        Parallel.Invoke(
            () => Parallel.For(0, countPerBook, i => _ = engine.SubmitWithResult(btc, NewLimitOrder($"B{i}", OrderSide.Buy, 100m, 1m))),
            () => Parallel.For(0, countPerBook, i => _ = engine.SubmitWithResult(eth, NewLimitOrder($"S{i}", OrderSide.Sell, 200m, 1m))));

        Assert.Equal(countPerBook, engine.GetBids(btc).Count);
        Assert.Equal(countPerBook, engine.GetAsks(eth).Count);
    }

    [Fact]
    public void SubmitWithResult_ShouldRejectOrderThatViolatesInstrumentTickSize()
    {
        var btc = new InstrumentId("BTC/USD");
        var engine = new Engine(new Dictionary<InstrumentId, InstrumentConfig>
        {
            [btc] = new(TickSize: 0.5m, LotSize: 0.1m, MinOrderSize: 0.1m)
        });

        var result = engine.SubmitWithResult(btc, NewLimitOrder("B1", OrderSide.Buy, 100.3m, 1m));

        Assert.False(result.Accepted);
        Assert.Equal("InvalidPrice", result.RejectionReason);
        Assert.Empty(engine.GetBids(btc));
    }

    [Fact]
    public void SubmitWithResult_ShouldRejectOrderThatViolatesLotOrMinSize()
    {
        var btc = new InstrumentId("BTC/USD");
        var engine = new Engine(new Dictionary<InstrumentId, InstrumentConfig>
        {
            [btc] = new(TickSize: 0.5m, LotSize: 0.25m, MinOrderSize: 0.5m)
        });

        var belowMin = engine.SubmitWithResult(btc, NewLimitOrder("B1", OrderSide.Buy, 100m, 0.25m));
        var badLot = engine.SubmitWithResult(btc, NewLimitOrder("B2", OrderSide.Buy, 100m, 0.6m));

        Assert.False(belowMin.Accepted);
        Assert.Equal("InvalidQuantity", belowMin.RejectionReason);
        Assert.False(badLot.Accepted);
        Assert.Equal("InvalidQuantity", badLot.RejectionReason);
        Assert.Empty(engine.GetBids(btc));
    }

    [Fact]
    public void SubmitWithResult_ShouldReturnNoLiquidityReasonForUnfilledMarketOrder()
    {
        var engine = new Engine();
        var btc = new InstrumentId("BTC/USD");

        var result = engine.SubmitWithResult(btc, NewMarketOrder("MB1", OrderSide.Buy, 1m));

        Assert.False(result.Accepted);
        Assert.Equal("NoLiquidity", result.RejectionReason);
        Assert.Empty(result.Trades);
    }

    private static Order NewLimitOrder(string id, OrderSide side, decimal price, decimal quantity)
        => new(id, side, OrderType.Limit, price, quantity);

    private static Order NewMarketOrder(string id, OrderSide side, decimal quantity)
        => new(id, side, OrderType.Market, 0m, quantity);
}
