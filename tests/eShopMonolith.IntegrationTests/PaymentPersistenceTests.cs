using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Domain.Services;
using eShopMonolith.Domain.ValueObjects;
using eShopMonolith.Infrastructure.Context;
using eShopMonolith.Infrastructure.Identity;
using eShopMonolith.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace eShopMonolith.IntegrationTests;

/// <summary>What the database keeps and guarantees about a payment, and that a cancel never forgets it.</summary>
[Collection(WebAppCollection.Name)]
public sealed class PaymentPersistenceTests(EShopWebApplicationFactory factory)
{
    private static readonly DateTime Now = new(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);

    private static string Reference() => Guid.NewGuid().ToString("N");

    /// <summary>An online order of 2 units at 30.00, from a stock of 5.</summary>
    private async Task<(Guid OrderId, Guid ProductId, string UserId)> PlaceOnlineAsync(
        string? providerReference = null, bool paid = false, PaymentChannel channel = PaymentChannel.ProviderPage)
    {
        var customer = await factory.RegisterCustomerAsync();
        var userId = await factory.WithServiceAsync<UserManager<AppUser>, string>(async users => (await users.FindByEmailAsync(customer.Email))!.Id);
        var productId = await factory.CreateProductAsync(await factory.CreateCategoryAsync(), price: 30m, stock: 5);

        return await factory.WithServiceAsync<AppDbContext, (Guid, Guid, string)>(async db =>
        {
            var product = await db.Set<Product>().SingleAsync(p => p.Id == productId);
            var order = Order.PlaceForOnlinePayment(
                $"T-{Random.Shared.NextInt64(1_000_000_000_000)}",
                await db.Set<Customer>().SingleAsync(c => c.UserId == userId),
                DeliveryAddress.Create("Ana", "Main 1", "Skopje", "1000", "North Macedonia", "+389 70 000 000"),
                [(product, 2, PriceQuote.Regular(30m))], "Bank", channel);
            order.Payment!.RecordStart(providerReference ?? Reference(), channel == PaymentChannel.Card ? null : "https://bank.test/pay/1");
            if (paid)
                order.ConfirmPayment(Reference(), 60m, "USD", Now);

            db.Add(order);
            await db.SaveChangesAsync();
            return (order.Id, productId, userId);
        });
    }

    private Task<Order> LoadAsync(Guid orderId) =>
        factory.WithServiceAsync<AppDbContext, Order>(db => db.Set<Order>().AsNoTracking().Include(o => o.Payment).SingleAsync(o => o.Id == orderId));

    private Task<int> StockOfAsync(Guid productId) =>
        factory.WithServiceAsync<AppDbContext, int>(db => db.Set<Product>().Where(p => p.Id == productId).Select(p => p.Stock.Value).SingleAsync());

    [Fact]
    public async Task A_payment_is_stored_with_its_order()
    {
        var reference = Reference();
        var (orderId, _, _) = await PlaceOnlineAsync(reference, paid: true);

        var order = await LoadAsync(orderId);

        Assert.Equal((PaymentMethod.Online, OrderStatus.Placed), (order.PaymentMethod, order.Status));
        var payment = order.Payment!;
        Assert.Equal(("Bank", PaymentStatus.Completed, 60m, "USD"), (payment.Provider, payment.Status, payment.Amount, payment.Currency));
        Assert.Equal((reference, "https://bank.test/pay/1"), (payment.ProviderReference, payment.ApprovalUrl));
        Assert.Equal((Now, DateTimeKind.Utc), (payment.CompletedAtUtc!.Value, payment.CompletedAtUtc.Value.Kind));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Cancelling_a_paid_order_stores_the_refund_to_do(bool byCustomer)
    {
        // Loaded without its payment, the order would be cancelled and the customer's money kept.
        var (orderId, productId, userId) = await PlaceOnlineAsync(paid: true);

        var cancelled = byCustomer
            ? await factory.WithServiceAsync<IOrderService, Result>(s => s.CancelAsync(userId, orderId))
            : await factory.WithServiceAsync<IOrderAdminService, Result>(s => s.CancelAsync(orderId));

        Assert.True(cancelled.IsSuccess, cancelled.IsFailure ? cancelled.Error.Message : null);
        var order = await LoadAsync(orderId);
        Assert.Equal((OrderStatus.Cancelled, PaymentStatus.RefundPending), (order.Status, order.Payment!.Status));
        Assert.Equal(5, await StockOfAsync(productId));
    }

    [Fact]
    public async Task Two_confirmations_at_once_are_not_both_saved()
    {
        var (orderId, _, _) = await PlaceOnlineAsync();
        await using var first = factory.Services.CreateAsyncScope();
        await using var second = factory.Services.CreateAsyncScope();
        foreach (var scope in new[] { first, second })
        {
            var order = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<Order>()
                .Include(o => o.Payment).SingleAsync(o => o.Id == orderId);
            order.ConfirmPayment("CAPTURE", 60m, "USD", Now);
        }

        var firstSaved = await first.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
        var secondSaved = await second.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync();

        Assert.True(firstSaved.IsSuccess);
        Assert.Equal(CommonErrors.ConcurrencyConflict, secondSaved.Error);
    }

    [Fact]
    public async Task A_refund_is_not_finished_twice()
    {
        // The order's own row does not change here: the payment needs a row version of its own.
        var (orderId, _, _) = await PlaceOnlineAsync(paid: true);
        await factory.WithServiceAsync<IOrderAdminService, Result>(s => s.CancelAsync(orderId));
        await using var first = factory.Services.CreateAsyncScope();
        await using var second = factory.Services.CreateAsyncScope();
        foreach (var scope in new[] { first, second })
        {
            var order = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<Order>()
                .Include(o => o.Payment).SingleAsync(o => o.Id == orderId);
            order.Payment!.MarkRefunded(Now);
        }

        Assert.True((await first.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync()).IsSuccess);
        Assert.Equal(CommonErrors.ConcurrencyConflict,
            (await second.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync()).Error);
    }

    [Fact]
    public async Task One_purchase_at_the_provider_pays_only_one_order()
    {
        var reference = Reference();
        await PlaceOnlineAsync(reference);

        await Assert.ThrowsAsync<DbUpdateException>(() => PlaceOnlineAsync(reference));
    }

    [Fact]
    public async Task A_declined_card_is_remembered_and_the_next_one_can_start()
    {
        var (reference, next) = (Reference(), Reference());
        var (orderId, _, _) = await PlaceOnlineAsync(reference, channel: PaymentChannel.Card);

        // A context of its own for each step, like two requests: only what the database keeps counts.
        await ChangePaymentAsync(orderId, p => p.RecordDecline(reference));
        var declined = (await LoadAsync(orderId)).Payment!;
        await ChangePaymentAsync(orderId, p => p.RecordStart(next, null));
        var restarted = (await LoadAsync(orderId)).Payment!;

        Assert.Equal((PaymentChannel.Card, 1, null), (declined.Channel, declined.DeclinedCards, declined.ProviderReference));
        Assert.Equal((PaymentChannel.Card, 1, next), (restarted.Channel, restarted.DeclinedCards, restarted.ProviderReference));

        Task<int> ChangePaymentAsync(Guid id, Action<Payment> change) => factory.WithServiceAsync<AppDbContext, int>(async db =>
        {
            change((await db.Set<Order>().Include(o => o.Payment).SingleAsync(o => o.Id == id)).Payment!);
            return await db.SaveChangesAsync();
        });
    }

    [Theory]
    [InlineData(nameof(Payment.Channel), (int)PaymentChannel.ProviderPage)]
    [InlineData(nameof(Payment.DeclinedCards), 0)]
    public async Task A_payment_from_a_version_that_knows_no_cards_is_made_on_the_provider_s_page(string column, int expected)
    {
        var defaultValue = await factory.WithServiceAsync<AppDbContext, string?>(db => db.Database
            .SqlQuery<string?>($"SELECT COLUMN_DEFAULT AS [Value] FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME = 'Payments' AND COLUMN_NAME = {column}")
            .SingleOrDefaultAsync());

        Assert.Equal($"(({expected}))", defaultValue);
    }

    [Fact]
    public async Task An_order_from_a_version_that_knows_no_payments_is_paid_on_delivery()
    {
        // During a deployment the old app writes to the new schema, without the new column.
        var defaultValue = await factory.WithServiceAsync<AppDbContext, string?>(db => db.Database
            .SqlQuery<string?>($"SELECT COLUMN_DEFAULT AS [Value] FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME = 'Orders' AND COLUMN_NAME = 'PaymentMethod'")
            .SingleAsync());

        Assert.Equal($"(({(int)PaymentMethod.OnDelivery}))", defaultValue);
    }

    [Fact]
    public async Task EF_Core_finds_nothing_doubtful_in_the_mapping()
    {
        // It checks the model once, when the first context of the test run is used, and warns with every start in production.
        await factory.WithServiceAsync<AppDbContext, bool>(db => db.Set<Order>().AnyAsync());

        Assert.DoesNotContain(factory.Logs.Entries, e => e.Category.StartsWith("Microsoft.EntityFrameworkCore.Model", StringComparison.Ordinal)
            && e.Level >= Microsoft.Extensions.Logging.LogLevel.Warning);
    }
}
