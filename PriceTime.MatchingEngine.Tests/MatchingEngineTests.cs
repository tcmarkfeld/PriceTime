using PriceTime.MatchingEngine.Application.Services;
using Engine = PriceTime.MatchingEngine.Application.Services.MatchingEngine;
using PriceTime.MatchingEngine.Domain.Entities;
using PriceTime.MatchingEngine.Domain.Enums;

namespace PriceTime.MatchingEngine.Tests;

public sealed class MatchingEngineTests
{
    [Fact]
    public void Submit_ShouldIsolateBooksPerInstrument()
    {
        var engine = new Engine();
        var btc = new InstrumentId("BTC/USD");
        var eth = new InstrumentId("ETH/USD");

        engine.Submit(btc, NewLimitOrder("B1", OrderSide.Buy, 100m, 1m));
        engine.Submit(eth, NewLimitOrder("S1", OrderSide.Sell, 200m, 1m));

        Assert.Single(engine.GetBids(btc));
        Assert.Empty(engine.GetAsks(btc));
        Assert.Single(engine.GetAsks(eth));
        Assert.Empty(engine.GetBids(eth));
    }

    [Fact]
    public void Submit_ShouldNotCrossMatchAcrossInstruments()
    {
        var engine = new Engine();
        var btc = new InstrumentId("BTC/USD");
        var eth = new InstrumentId("ETH/USD");

        engine.Submit(btc, NewLimitOrder("S1", OrderSide.Sell, 100m, 1m));
        var trades = engine.Submit(eth, NewLimitOrder("B1", OrderSide.Buy, 200m, 1m));

        Assert.Empty(trades);
        Assert.Single(engine.GetAsks(btc));
        Assert.Single(engine.GetBids(eth));
    }

    [Fact]
    public void Submit_ShouldBeThreadSafeForSameInstrument()
    {
        var engine = new Engine();
        var btc = new InstrumentId("BTC/USD");
        var orderCount = 200;

        Parallel.For(0, orderCount, i =>
        {
            engine.Submit(btc, NewLimitOrder($"B{i}", OrderSide.Buy, 100m, 1m));
        });

        Assert.Equal(orderCount, engine.GetBids(btc).Count);
    }

    [Fact]
    public void Submit_ShouldBeThreadSafeAcrossDifferentInstruments()
    {
        var engine = new Engine();
        var btc = new InstrumentId("BTC/USD");
        var eth = new InstrumentId("ETH/USD");
        var countPerBook = 100;

        Parallel.Invoke(
            () => Parallel.For(0, countPerBook, i => engine.Submit(btc, NewLimitOrder($"B{i}", OrderSide.Buy, 100m, 1m))),
            () => Parallel.For(0, countPerBook, i => engine.Submit(eth, NewLimitOrder($"S{i}", OrderSide.Sell, 200m, 1m))));

        Assert.Equal(countPerBook, engine.GetBids(btc).Count);
        Assert.Equal(countPerBook, engine.GetAsks(eth).Count);
    }

    private static Order NewLimitOrder(string id, OrderSide side, decimal price, decimal quantity)
        => new(id, side, OrderType.Limit, price, quantity);
}
