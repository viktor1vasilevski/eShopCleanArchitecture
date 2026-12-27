using eShopMonolith.Application.Responses.Statistics;
using eShopMonolith.Application.Services;
using eShopMonolith.Application.Tests.Fakes;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Domain.Services;
using eShopMonolith.Domain.ValueObjects;

namespace eShopMonolith.Application.Tests.Services;

public sealed class ShopStatisticsServiceTests
{
    private static readonly DateTime Now = new(2026, 12, 17, 15, 0, 0, DateTimeKind.Utc);

    private readonly FakeOrderRepository _orders = new();
    private readonly FakeProductRepository _products = new();
    private readonly FakeReviewRepository _reviews = new();
    private readonly Category _lamps = Category.Create("Lamps", null);
    private readonly Customer _ana = Customer.Create("user-ana", "Ana");

    private ShopStatisticsService CreateService() =>
        new(_orders, _products, _reviews, new FakeTimeProvider(new DateTimeOffset(Now)));

    private Product AddProduct(int stock = 50, decimal price = 10m)
    {
        var product = Product.Create($"Lamp {_products.Items.Count}", null, price, stock, _lamps);
        _products.Items.Add(product);
        return product;
    }

    private Order PlaceOrder(DateTime placedAtUtc, decimal price = 10m, int quantity = 1)
    {
        var product = AddProduct(price: price);
        var order = Order.Place(
            $"2026-{_orders.Items.Count + 1:D6}", _ana,
            DeliveryAddress.Create("Ana", "Main 1", "Skopje", "1000", "MK", "+389 70 000 000"),
            [(product, quantity, PriceQuote.Regular(price))]);
        _orders.Items.Add(order.CreatedAt(placedAtUtc));
        return order;
    }

    [Fact]
    public async Task Sales_cover_the_last_thirty_days_with_zeros_and_leave_out_cancelled_and_older_orders()
    {
        PlaceOrder(Now.AddHours(-1), price: 10m, quantity: 2);
        PlaceOrder(Now.AddHours(-2), price: 5m);
        PlaceOrder(Now.AddHours(-3), price: 99m).Cancel();
        PlaceOrder(new DateTime(2026, 11, 18, 0, 0, 0, DateTimeKind.Utc), price: 7m); // the first of the 30 days
        PlaceOrder(new DateTime(2026, 11, 17, 23, 59, 0, DateTimeKind.Utc), price: 50m); // the day before

        var sales = (await CreateService().GetAsync()).Sales;

        Assert.Equal(ShopStatisticsResponse.SalesDays, sales.Count);
        Assert.Equal(new DailySalesResponse(new DateOnly(2026, 11, 18), 1, 7m), sales[0]);
        Assert.Equal(new DailySalesResponse(new DateOnly(2026, 12, 17), 2, 25m), sales[^1]);
        Assert.All(sales.Skip(1).SkipLast(1), day => Assert.Equal(0, day.OrderCount));
    }

    [Fact]
    public async Task An_order_that_waits_for_its_payment_is_not_a_sale_yet()
    {
        var order = Order.PlaceForOnlinePayment(
            "2026-000001", _ana, DeliveryAddress.Create("Ana", "Main 1", "Skopje", "1000", "MK", "+389 70 000 000"),
            [(AddProduct(), 1, PriceQuote.Regular(10m))], "Bank", PaymentChannel.ProviderPage);
        _orders.Items.Add(order.CreatedAt(Now));

        Assert.All((await CreateService().GetAsync()).Sales, day => Assert.Equal(0, day.OrderCount));
    }

    [Fact]
    public async Task Orders_by_status_list_every_status_in_order_with_zeros()
    {
        PlaceOrder(Now);
        PlaceOrder(Now).Ship();
        PlaceOrder(Now).Cancel();

        var statistics = await CreateService().GetAsync();

        Assert.Equal(
            [
                new(OrderStatus.Placed, 1), new(OrderStatus.Shipped, 1),
                new(OrderStatus.Delivered, 0), new(OrderStatus.Cancelled, 1), new(OrderStatus.AwaitingPayment, 0),
            ],
            statistics.OrdersByStatus);
        Assert.Equal(3, statistics.OrderCount);
    }

    [Fact]
    public async Task Stock_levels_count_only_products_visible_in_the_shop()
    {
        AddProduct(stock: StockLevelsResponse.LowStockLimit + 1);
        AddProduct(stock: StockLevelsResponse.LowStockLimit);
        AddProduct(stock: 1);
        AddProduct(stock: 0);
        AddProduct(stock: 0).Deactivate();

        var stock = (await CreateService().GetAsync()).Stock;

        Assert.Equal(new StockLevelsResponse(InStock: 1, Low: 2, OutOfStock: 1), stock);
    }

    [Fact]
    public async Task Ratings_count_approved_reviews_only_five_stars_first()
    {
        var lamp = AddProduct();
        foreach (var (rating, approve) in new[] { (5, true), (5, true), (3, true), (1, false) })
        {
            var review = Review.Create(lamp, Customer.Create($"user-{_reviews.Items.Count}", "Ana"), rating, null, "Fine lamp.");
            if (approve)
                review.Approve();
            _reviews.Items.Add(review);
        }

        var statistics = await CreateService().GetAsync();

        Assert.Equal([new(5, 2), new(4, 0), new(3, 1), new(2, 0), new(1, 0)], statistics.Ratings);
        Assert.Equal(3, statistics.ReviewCount);
    }
}
