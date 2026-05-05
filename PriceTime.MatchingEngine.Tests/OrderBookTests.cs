using PriceTime.MatchingEngine.Domain.Entities;
using PriceTime.MatchingEngine.Domain.Enums;
using PriceTime.MatchingEngine.Application.Services;

namespace PriceTime.MatchingEngine.Tests;

public sealed class OrderBookTests
{
    [Fact]
    public void AddOrder_ShouldSortBidsDescAndTimeAsc()
    {
        var book = new OrderBookService();
        var t0 = new DateTime(2026, 5, 5, 10, 0, 0, DateTimeKind.Utc);

        var olderAtBestPrice = NewOrder("B1", OrderSide.Buy, 102m, 10m, t0);
        var lowerPrice = NewOrder("B2", OrderSide.Buy, 101m, 10m, t0.AddSeconds(1));
        var newerAtBestPrice = NewOrder("B3", OrderSide.Buy, 102m, 10m, t0.AddSeconds(2));

        book.AddOrder(lowerPrice);
        book.AddOrder(newerAtBestPrice);
        book.AddOrder(olderAtBestPrice);

        var bids = book.GetBids();
        Assert.Equal(["B1", "B3", "B2"], bids.Select(x => x.OrderId));
    }

    [Fact]
    public void AddOrder_ShouldSortAsksAscAndTimeAsc()
    {
        var book = new OrderBookService();
        var t0 = new DateTime(2026, 5, 5, 10, 0, 0, DateTimeKind.Utc);

        book.AddOrder(NewOrder("S1", OrderSide.Sell, 100m, 2m, t0));
        book.AddOrder(NewOrder("S2", OrderSide.Sell, 99m, 2m, t0.AddSeconds(1)));
        book.AddOrder(NewOrder("S3", OrderSide.Sell, 100m, 2m, t0.AddSeconds(2)));

        var asks = book.GetAsks();
        Assert.Equal(["S2", "S1", "S3"], asks.Select(x => x.OrderId));
    }

    [Fact]
    public void AddOrder_ShouldEnforceFifoWithinSamePriceLevel()
    {
        var book = new OrderBookService();
        book.AddOrder(NewOrder("B1", OrderSide.Buy, 100m, 1m));
        book.AddOrder(NewOrder("B2", OrderSide.Buy, 100m, 1m));
        book.AddOrder(NewOrder("B3", OrderSide.Buy, 100m, 1m));

        var bids = book.GetBids();
        Assert.Equal(["B1", "B2", "B3"], bids.Select(x => x.OrderId));
    }

    [Fact]
    public void AddOrder_ShouldRejectDuplicateOrderIds()
    {
        var book = new OrderBookService();
        Assert.True(book.AddOrder(NewOrder("D1", OrderSide.Buy, 100m, 1m)));
        Assert.False(book.AddOrder(NewOrder("D1", OrderSide.Sell, 101m, 1m)));
    }

    [Fact]
    public void CancelOrder_ShouldCancelExistingOrderAndRemoveFromBook()
    {
        var book = new OrderBookService();
        var order = NewOrder("C1", OrderSide.Buy, 100m, 5m);
        book.AddOrder(order);

        var cancelled = book.CancelOrder("C1");

        Assert.True(cancelled);
        Assert.Equal(OrderStatus.Cancelled, order.Status);
        Assert.Empty(book.GetBids());
    }

    [Fact]
    public void CancelOrder_ShouldReturnFalseForMissingOrder()
    {
        var book = new OrderBookService();
        Assert.False(book.CancelOrder("missing"));
    }

    [Fact]
    public void ModifyOrder_ShouldUpdateQuantityOnly()
    {
        var book = new OrderBookService();
        var order = NewOrder("M1", OrderSide.Sell, 101m, 10m);
        book.AddOrder(order);

        var modified = book.ModifyOrder("M1", 7m);

        Assert.True(modified);
        Assert.Equal(7m, order.Quantity);
        Assert.Equal(7m, order.RemainingQuantity);
        Assert.Equal("M1", book.GetAsks().Single().OrderId);
    }

    [Fact]
    public void ModifyOrder_ShouldReorderWhenPriceChanges()
    {
        var book = new OrderBookService();
        book.AddOrder(NewOrder("M2", OrderSide.Buy, 100m, 2m));
        book.AddOrder(NewOrder("M3", OrderSide.Buy, 99m, 2m));

        var modified = book.ModifyOrder("M3", 2m, 101m);

        Assert.True(modified);
        Assert.Equal(["M3", "M2"], book.GetBids().Select(x => x.OrderId));
    }

    [Fact]
    public void ModifyOrder_ShouldRejectCancelledOrder()
    {
        var book = new OrderBookService();
        var order = NewOrder("M4", OrderSide.Buy, 100m, 4m);
        book.AddOrder(order);
        book.CancelOrder("M4");

        var modified = book.ModifyOrder("M4", 3m, 101m);

        Assert.False(modified);
        Assert.Equal(OrderStatus.Cancelled, order.Status);
    }

    [Fact]
    public void ModifyOrder_ShouldRejectFilledOrder()
    {
        var book = new OrderBookService();
        var order = NewOrder("M5", OrderSide.Sell, 105m, 3m);
        book.AddOrder(order);
        Assert.True(order.TryApplyFill(3m));

        var modified = book.ModifyOrder("M5", 2m);

        Assert.False(modified);
        Assert.Equal(OrderStatus.Filled, order.Status);
    }

    [Fact]
    public void EdgeCase_EmptyBookOperations_ShouldBeSafe()
    {
        var book = new OrderBookService();

        Assert.Empty(book.GetBids());
        Assert.Empty(book.GetAsks());
        Assert.False(book.CancelOrder("none"));
        Assert.False(book.ModifyOrder("none", 1m));
    }

    [Fact]
    public void EdgeCase_SingleOrderScenario_ShouldBehaveCorrectly()
    {
        var book = new OrderBookService();
        var order = NewOrder("E1", OrderSide.Buy, 100m, 1m);

        Assert.True(book.AddOrder(order));
        Assert.Single(book.GetBids());
        Assert.True(book.ModifyOrder("E1", 2m));
        Assert.Equal(2m, order.Quantity);
        Assert.True(book.CancelOrder("E1"));
        Assert.Empty(book.GetBids());
    }

    private static Order NewOrder(string id, OrderSide side, decimal price, decimal quantity, DateTime? timestamp = null)
        => new(id, side, OrderType.Limit, price, quantity, timestamp);
}
