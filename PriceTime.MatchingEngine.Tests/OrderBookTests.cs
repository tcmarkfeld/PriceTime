using PriceTime.MatchingEngine.Application.Services;
using PriceTime.MatchingEngine.Domain.Entities;
using PriceTime.MatchingEngine.Domain.Enums;

namespace PriceTime.MatchingEngine.Tests;

public sealed class OrderBookTests
{
    [Fact]
    public void AddOrder_ShouldPreserveBidPriceArrivalOrdering()
    {
        var sut = new OrderBook();
        var t0 = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        sut.AddOrder(NewLimitOrder("B2", OrderSide.Buy, 100m, 1m, t0.AddSeconds(1)));
        sut.AddOrder(NewLimitOrder("B3", OrderSide.Buy, 101m, 1m, t0.AddSeconds(2)));
        sut.AddOrder(NewLimitOrder("B1", OrderSide.Buy, 101m, 1m, t0));

        Assert.Equal(["B3", "B1", "B2"], sut.GetBids().Select(x => x.OrderId));
    }

    [Fact]
    public void AddOrder_ShouldPreserveAskPriceArrivalOrdering()
    {
        var sut = new OrderBook();
        var t0 = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        sut.AddOrder(NewLimitOrder("S1", OrderSide.Sell, 101m, 1m, t0));
        sut.AddOrder(NewLimitOrder("S3", OrderSide.Sell, 102m, 1m, t0.AddSeconds(2)));
        sut.AddOrder(NewLimitOrder("S2", OrderSide.Sell, 101m, 1m, t0.AddSeconds(1)));

        Assert.Equal(["S1", "S2", "S3"], sut.GetAsks().Select(x => x.OrderId));
    }

    [Fact]
    public void AddOrder_ShouldEnforceFifoWithinSamePriceLevel()
    {
        var sut = new OrderBook();
        sut.AddOrder(NewLimitOrder("B1", OrderSide.Buy, 100m, 1m));
        sut.AddOrder(NewLimitOrder("B2", OrderSide.Buy, 100m, 1m));
        sut.AddOrder(NewLimitOrder("B3", OrderSide.Buy, 100m, 1m));

        Assert.Equal(["B1", "B2", "B3"], sut.GetBids().Select(x => x.OrderId));
    }

    [Fact]
    public void CancelOrder_ShouldCancelExistingOrder()
    {
        var sut = new OrderBook();
        var order = NewLimitOrder("C1", OrderSide.Buy, 100m, 1m);
        sut.AddOrder(order);

        var cancelled = sut.CancelOrder("C1");

        Assert.True(cancelled);
        Assert.Equal(OrderStatus.Cancelled, order.Status);
        Assert.Empty(sut.GetBids());
    }

    [Fact]
    public void CancelOrder_ShouldReturnFalseForMissingOrder()
    {
        var sut = new OrderBook();
        Assert.False(sut.CancelOrder("missing"));
    }

    [Fact]
    public void ModifyOrder_ShouldUpdateQuantityOnly()
    {
        var sut = new OrderBook();
        var order = NewLimitOrder("M1", OrderSide.Sell, 101m, 10m);
        sut.AddOrder(order);

        var ok = sut.ModifyOrder("M1", 7m);

        Assert.True(ok);
        Assert.Equal(7m, order.Quantity);
        Assert.Equal(7m, order.RemainingQuantity);
    }

    [Fact]
    public void ModifyOrder_ShouldRepositionWhenPriceChanges()
    {
        var sut = new OrderBook();
        sut.AddOrder(NewLimitOrder("B1", OrderSide.Buy, 100m, 1m));
        sut.AddOrder(NewLimitOrder("B2", OrderSide.Buy, 99m, 1m));

        var ok = sut.ModifyOrder("B2", 1m, 101m);

        Assert.True(ok);
        Assert.Equal(["B2", "B1"], sut.GetBids().Select(x => x.OrderId));
    }

    [Fact]
    public void ModifyOrder_ShouldRejectFilledOrCancelledOrders()
    {
        var sut = new OrderBook();
        var filled = NewLimitOrder("F1", OrderSide.Sell, 101m, 1m);
        sut.AddOrder(filled);
        filled.TryApplyFill(1m);

        var cancelled = NewLimitOrder("C2", OrderSide.Sell, 102m, 1m);
        sut.AddOrder(cancelled);
        sut.CancelOrder("C2");

        Assert.False(sut.ModifyOrder("F1", 2m));
        Assert.False(sut.ModifyOrder("C2", 2m));
    }

    [Fact]
    public void ProcessOrder_ShouldCreateSingleFullMatch()
    {
        var sut = new OrderBook();
        sut.AddOrder(NewLimitOrder("S1", OrderSide.Sell, 101m, 5m));
        var incoming = NewLimitOrder("B1", OrderSide.Buy, 101m, 5m);

        var trades = sut.ProcessWithResult(incoming).Trades;

        Assert.Single(trades);
        Assert.Equal(OrderStatus.Filled, incoming.Status);
        Assert.Empty(sut.GetAsks());
    }

    [Fact]
    public void ProcessOrder_ShouldPartiallyFillAcrossSingleLevel()
    {
        var sut = new OrderBook();
        sut.AddOrder(NewLimitOrder("S1", OrderSide.Sell, 100m, 10m));
        var incoming = NewLimitOrder("B1", OrderSide.Buy, 100m, 4m);

        var trades = sut.ProcessWithResult(incoming).Trades;

        Assert.Single(trades);
        Assert.Equal(4m, trades[0].Quantity);
        Assert.Equal(OrderStatus.Filled, incoming.Status);
        Assert.Equal(6m, sut.GetAsks().Single().RemainingQuantity);
    }

    [Fact]
    public void ProcessOrder_ShouldConsumeMultiplePriceLevels()
    {
        var sut = new OrderBook();
        sut.AddOrder(NewLimitOrder("S1", OrderSide.Sell, 100m, 2m));
        sut.AddOrder(NewLimitOrder("S2", OrderSide.Sell, 101m, 3m));
        var incoming = NewLimitOrder("B1", OrderSide.Buy, 101m, 4m);

        var trades = sut.ProcessWithResult(incoming).Trades;

        Assert.Equal(2, trades.Count);
        Assert.Equal(2m, trades[0].Quantity);
        Assert.Equal(2m, trades[1].Quantity);
        Assert.Equal(1m, sut.GetAsks().Single().RemainingQuantity);
        Assert.Equal("S2", sut.GetAsks().Single().OrderId);
    }

    [Fact]
    public void ProcessOrder_ShouldMatchFifoForSamePrice()
    {
        var sut = new OrderBook();
        var t0 = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        sut.AddOrder(NewLimitOrder("S1", OrderSide.Sell, 100m, 2m, t0));
        sut.AddOrder(NewLimitOrder("S2", OrderSide.Sell, 100m, 2m, t0.AddSeconds(1)));
        var incoming = NewLimitOrder("B1", OrderSide.Buy, 100m, 3m);

        var trades = sut.ProcessWithResult(incoming).Trades;

        Assert.Equal(2, trades.Count);
        Assert.Equal("S1", trades[0].SellOrderId);
        Assert.Equal("S2", trades[1].SellOrderId);
        Assert.Equal(1m, sut.GetAsks().Single().RemainingQuantity);
    }

    [Fact]
    public void ProcessOrder_MarketBuy_ShouldConsumeBestAsksRegardlessOfPrice()
    {
        var sut = new OrderBook();
        sut.AddOrder(NewLimitOrder("S1", OrderSide.Sell, 100m, 1m));
        sut.AddOrder(NewLimitOrder("S2", OrderSide.Sell, 105m, 2m));
        var incoming = NewMarketOrder("MB1", OrderSide.Buy, 3m);

        var trades = sut.ProcessWithResult(incoming).Trades;

        Assert.Equal(2, trades.Count);
        Assert.Equal(100m, trades[0].Price);
        Assert.Equal(105m, trades[1].Price);
        Assert.Equal(OrderStatus.Filled, incoming.Status);
        Assert.Empty(sut.GetAsks());
    }

    [Fact]
    public void ProcessOrder_MarketSell_ShouldConsumeBestBidsRegardlessOfPrice()
    {
        var sut = new OrderBook();
        sut.AddOrder(NewLimitOrder("B1", OrderSide.Buy, 105m, 1m));
        sut.AddOrder(NewLimitOrder("B2", OrderSide.Buy, 100m, 2m));
        var incoming = NewMarketOrder("MS1", OrderSide.Sell, 3m);

        var trades = sut.ProcessWithResult(incoming).Trades;

        Assert.Equal(2, trades.Count);
        Assert.Equal(105m, trades[0].Price);
        Assert.Equal(100m, trades[1].Price);
        Assert.Equal(OrderStatus.Filled, incoming.Status);
        Assert.Empty(sut.GetBids());
    }

    [Fact]
    public void ProcessOrder_MarketOrderWithNoLiquidity_ShouldCancelAndProduceNoTrades()
    {
        var sut = new OrderBook();
        var incoming = NewMarketOrder("M0", OrderSide.Buy, 2m);

        var trades = sut.ProcessWithResult(incoming).Trades;

        Assert.Empty(trades);
        Assert.Equal(OrderStatus.Cancelled, incoming.Status);
    }

    [Fact]
    public void ProcessOrder_NonCrossingLimit_ShouldRestOnBookWithNoTrade()
    {
        var sut = new OrderBook();
        sut.AddOrder(NewLimitOrder("S1", OrderSide.Sell, 102m, 1m));
        var incoming = NewLimitOrder("B1", OrderSide.Buy, 101m, 1m);

        var trades = sut.ProcessWithResult(incoming).Trades;

        Assert.Empty(trades);
        Assert.Equal(OrderStatus.New, incoming.Status);
        Assert.Equal("B1", sut.GetBids().Single().OrderId);
    }

    [Fact]
    public void ProcessOrder_TradePrice_ShouldBeRestingOrderPrice()
    {
        var sut = new OrderBook();
        sut.AddOrder(NewLimitOrder("S1", OrderSide.Sell, 100m, 2m));
        var incoming = NewLimitOrder("B1", OrderSide.Buy, 105m, 2m);

        var trade = sut.ProcessWithResult(incoming).Trades.Single();

        Assert.Equal(100m, trade.Price);
    }

    [Fact]
    public void ProcessOrder_TradeShouldAssignBuySellIdsCorrectly()
    {
        var sut = new OrderBook();
        sut.AddOrder(NewLimitOrder("B1", OrderSide.Buy, 100m, 1m));
        var incomingSell = NewLimitOrder("S1", OrderSide.Sell, 99m, 1m);

        var trade = sut.ProcessWithResult(incomingSell).Trades.Single();

        Assert.Equal("B1", trade.BuyOrderId);
        Assert.Equal("S1", trade.SellOrderId);
    }

    [Fact]
    public void ProcessOrder_ShouldReturnTradesInExecutionOrder()
    {
        var sut = new OrderBook();
        sut.AddOrder(NewLimitOrder("S1", OrderSide.Sell, 100m, 1m));
        sut.AddOrder(NewLimitOrder("S2", OrderSide.Sell, 101m, 1m));
        var incoming = NewLimitOrder("B1", OrderSide.Buy, 101m, 2m);

        var trades = sut.ProcessWithResult(incoming).Trades;

        Assert.Equal(["S1", "S2"], trades.Select(t => t.SellOrderId));
    }

    [Fact]
    public void ProcessOrder_ExactLiquidityExhaustion_ShouldClearBook()
    {
        var sut = new OrderBook();
        sut.AddOrder(NewLimitOrder("S1", OrderSide.Sell, 100m, 2m));
        sut.AddOrder(NewLimitOrder("S2", OrderSide.Sell, 101m, 3m));
        var incoming = NewLimitOrder("B1", OrderSide.Buy, 101m, 5m);

        var trades = sut.ProcessWithResult(incoming).Trades;

        Assert.Equal(2, trades.Count);
        Assert.Equal(OrderStatus.Filled, incoming.Status);
        Assert.Empty(sut.GetAsks());
    }

    [Fact]
    public void ProcessOrder_PartiallyFilledLimit_ShouldRestRemainingWithPartiallyFilledStatus()
    {
        var sut = new OrderBook();
        sut.AddOrder(NewLimitOrder("S1", OrderSide.Sell, 100m, 2m));
        var incoming = NewLimitOrder("B1", OrderSide.Buy, 100m, 5m);

        var trades = sut.ProcessWithResult(incoming).Trades;

        Assert.Single(trades);
        Assert.Equal(OrderStatus.PartiallyFilled, incoming.Status);
        Assert.Equal(3m, incoming.RemainingQuantity);
        Assert.Equal("B1", sut.GetBids().Single().OrderId);
        Assert.Equal(3m, sut.GetBids().Single().RemainingQuantity);
    }

    [Fact]
    public void EdgeCase_EmptyBookOperations_ShouldBeSafe()
    {
        var sut = new OrderBook();
        Assert.Empty(sut.GetBids());
        Assert.Empty(sut.GetAsks());
        Assert.False(sut.CancelOrder("missing"));
        Assert.False(sut.ModifyOrder("missing", 1m));
    }

    private static Order NewLimitOrder(string id, OrderSide side, decimal price, decimal quantity, DateTime? timestamp = null)
        => new(id, side, OrderType.Limit, price, quantity, timestamp);

    private static Order NewMarketOrder(string id, OrderSide side, decimal quantity, DateTime? timestamp = null)
        => new(id, side, OrderType.Market, 0m, quantity, timestamp);
}
