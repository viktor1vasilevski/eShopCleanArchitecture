using eShopMonolith.Application.Responses.Order;
using eShopMonolith.Application.Services;
using eShopMonolith.Application.Tests.Fakes;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Services;
using eShopMonolith.Domain.ValueObjects;

namespace eShopMonolith.Application.Tests.Services;

public sealed class CustomerAdminServiceTests
{
    private const string UserId = "user-1";

    private readonly FakeCustomerDirectory _directory = new();
    private readonly FakeRepository<Order> _orders = new();
    private readonly FakeRepository<Review> _reviews = new();

    private CustomerAdminService CreateService() => new(_directory, _orders, _reviews);

    [Fact]
    public async Task The_details_show_only_the_newest_orders_and_reviews()
    {
        // An admin page must not load an unbounded list; the totals come from the summary.
        var customer = Customer.Create(UserId, "Ana");
        var category = Category.Create("Lamps", null);
        var address = DeliveryAddress.Create("Ana", "Main 1", "Skopje", "1000", "North Macedonia", "+389 70 000 000");
        for (var i = 0; i < 25; i++)
        {
            var product = Product.Create($"Lamp {i}", null, 10m, 5, category);
            _orders.Items.Add(Order.Place($"2026-{i:D6}", customer, address, [(product, 1, PriceQuote.Regular(10m))]));
            _reviews.Items.Add(Review.Create(product, customer, 5, null, "Fine"));
        }

        _directory.Summaries[UserId] = new CustomerSummaryResponse(UserId, "ana@test.local", "Ana", DateTime.UtcNow, false, 25, 25, Guid.NewGuid());

        var details = (await CreateService().GetAsync(UserId)).Value;

        Assert.Equal(CustomerDetailsResponse.LatestCount, details.Orders.Count);
        Assert.Equal(CustomerDetailsResponse.LatestCount, details.Reviews.Count);
        Assert.True(details.HasMoreOrders);
        Assert.True(details.HasMoreReviews);
    }

    [Fact]
    public async Task A_customer_with_few_orders_has_nothing_more_to_show()
    {
        _directory.Summaries[UserId] = new CustomerSummaryResponse(UserId, "ana@test.local", "Ana", DateTime.UtcNow, false, 0, 0, Guid.NewGuid());

        var details = (await CreateService().GetAsync(UserId)).Value;

        Assert.Empty(details.Orders);
        Assert.False(details.HasMoreOrders);
        Assert.False(details.HasMoreReviews);
    }
}
