using System.Net;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Responses.Order;
using eShopMonolith.Application.Responses.Statistics;
using eShopMonolith.Domain.Enums;
using eShopMonolith.IntegrationTests.Infrastructure;

namespace eShopMonolith.IntegrationTests;

[Collection(WebAppCollection.Name)]
public sealed class DashboardTests(EShopWebApplicationFactory factory)
{
    private Task<ShopStatisticsResponse> StatisticsAsync() =>
        factory.WithServiceAsync<IShopStatisticsService, ShopStatisticsResponse>(s => s.GetAsync());

    private static int Placed(ShopStatisticsResponse statistics) =>
        statistics.OrdersByStatus.Single(s => s.Status == OrderStatus.Placed).Count;

    [Fact]
    public async Task A_new_order_and_new_products_move_the_figures()
    {
        // All tests share the database: compare before and after instead of expecting exact numbers.
        var before = await StatisticsAsync();
        var categoryId = await factory.CreateCategoryAsync();
        var lamp = await factory.CreateProductAsync(categoryId, price: 25m, stock: StockLevelsResponse.LowStockLimit);
        await factory.CreateProductAsync(categoryId, stock: 0);
        await factory.CreateProductAsync(categoryId, stock: 0, active: false);

        var customer = await factory.RegisterCustomerAsync();
        await customer.AddToBasketAsync(lamp);
        var checkout = await customer.CheckoutAsync();
        Assert.Equal(HttpStatusCode.Redirect, checkout.StatusCode);
        var orderId = Guid.Parse(checkout.Headers.Location!.OriginalString["/Orders/Details/".Length..]);
        var order = await factory.WithServiceAsync<IOrderAdminService, OrderDetailsResponse>(async s => (await s.GetAsync(orderId)).Value);

        var after = await StatisticsAsync();

        Assert.Equal(Placed(before) + 1, Placed(after));
        Assert.Equal(before.Stock.Low + 1, after.Stock.Low); // 5 before the order, 4 after: low either way
        Assert.Equal(before.Stock.OutOfStock + 1, after.Stock.OutOfStock); // the hidden one is not counted
        Assert.Equal(before.Sales[^1].OrderCount + 1, after.Sales[^1].OrderCount);
        Assert.Equal(before.Sales[^1].Revenue + order.Total, after.Sales[^1].Revenue);
    }

    [Fact]
    public async Task The_dashboard_shows_the_charts()
    {
        using var admin = await factory.CreateAdminClientAsync();

        var html = await admin.GetStringAsync("/Admin");

        Assert.Contains("Orders by status", html, StringComparison.Ordinal);
        Assert.Contains("Awaiting payment", html, StringComparison.Ordinal);
        Assert.Contains("Stock of visible products", html, StringComparison.Ordinal);
        Assert.Contains("Ratings", html, StringComparison.Ordinal);
        Assert.Contains("/js/admin/dashboard-charts.js", html, StringComparison.Ordinal);
    }
}
