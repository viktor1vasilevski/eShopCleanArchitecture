using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Messaging;
using eShopMonolith.Application.Requests.Order;
using eShopMonolith.Application.Requests.Payment;
using eShopMonolith.Application.Responses.Payment;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Infrastructure.Context;
using eShopMonolith.Infrastructure.Identity;
using eShopMonolith.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace eShopMonolith.IntegrationTests;

/// <summary>
/// The bank and the database share no transaction. What is left when two requests cross, or the connection breaks after
/// the money was taken.
/// </summary>
[Collection(WebAppCollection.Name)]
public sealed class PaymentFlowTests(EShopWebApplicationFactory factory)
{
    private const int InitialStock = 5;

    private static readonly CheckoutRequest OnlineOrder =
        new("Ana", "Main 1", "Skopje", "1000", "North Macedonia", "+389 70 000 000", PaymentMethod.Online);

    private static readonly PaymentReturnLinks Links = new(new Uri("https://localhost/return"), new Uri("https://localhost/cancel"));

    private sealed record Purchase(string UserId, Guid OrderId, Guid ProductId, FakePurchase AtBank);

    /// <summary>A real checkout of 2 units; the customer has been sent to the bank and approved.</summary>
    private async Task<Purchase> ApprovedAsync()
    {
        var (userId, orderId, productId) = await CheckoutAsync();
        Assert.True((await StartAsync(userId, orderId)).IsSuccess);
        var purchase = factory.Bank.PurchaseOf((await LoadAsync(orderId)).Payment!.Id);
        purchase.Approve();
        return new Purchase(userId, orderId, productId, purchase);
    }

    private async Task<(string UserId, Guid OrderId, Guid ProductId)> CheckoutAsync(PaymentChannel channel = PaymentChannel.ProviderPage)
    {
        var customer = await factory.RegisterCustomerAsync();
        var userId = await factory.WithServiceAsync<UserManager<AppUser>, string>(async users => (await users.FindByEmailAsync(customer.Email))!.Id);
        var productId = await factory.CreateProductAsync(await factory.CreateCategoryAsync(), price: 30m, stock: InitialStock);
        await customer.AddToBasketAsync(productId, quantity: 2);
        var placed = await factory.WithServiceAsync<ICheckoutService, Result<Guid>>(s => s.PlaceOrderAsync(userId, OnlineOrder with { PaymentChannel = channel }));
        Assert.True(placed.IsSuccess, placed.IsFailure ? placed.Error.Message : null);
        return (userId, placed.Value, productId);
    }

    /// <summary>The customer typed a card and confirmed it, but the bank will decline it.</summary>
    private async Task<Purchase> WithDeclinedCardAsync()
    {
        var (userId, orderId, productId) = await CheckoutAsync(PaymentChannel.Card);
        Assert.True((await StartCardAsync(userId, orderId)).IsSuccess);
        var purchase = factory.Bank.PurchaseOf((await LoadAsync(orderId)).Payment!.Id);
        purchase.CaptureResult = ProviderPaymentStatus.Declined;
        purchase.Approve();
        return new Purchase(userId, orderId, productId, purchase);
    }

    private Task<Result<string>> StartCardAsync(string userId, Guid orderId) =>
        factory.WithServiceAsync<IPaymentService, Result<string>>(s => s.StartCardAsync(userId, orderId, Links));

    private Task<Result<string>> StartAsync(string userId, Guid orderId) =>
        factory.WithServiceAsync<IPaymentService, Result<string>>(s => s.StartAsync(userId, orderId, Links));

    private Task<Result> ConfirmAsync(Purchase purchase) =>
        factory.WithServiceAsync<IPaymentService, Result>(s => s.ConfirmAsync(purchase.UserId, purchase.OrderId));

    private Task<bool> FinishOpenAsync() => factory.WithServiceAsync<IPaymentProcessor, bool>(async p =>
    {
        await p.FinishOpenAsync();
        return true;
    });

    private Task<int> MakeOverdueAsync(Guid orderId) => factory.WithServiceAsync<AppDbContext, int>(db =>
        db.Set<Order>().Where(o => o.Id == orderId).Select(o => o.Payment!)
            .ExecuteUpdateAsync(u => u.SetProperty(p => p.CreatedAtUtc, DateTime.UtcNow.AddHours(-2))));

    private Task<Order> LoadAsync(Guid orderId) => factory.WithServiceAsync<AppDbContext, Order>(db =>
        db.Set<Order>().AsNoTracking().Include(o => o.Payment).SingleAsync(o => o.Id == orderId));

    private Task<int> StockOfAsync(Guid productId) => factory.WithServiceAsync<AppDbContext, int>(db =>
        db.Set<Product>().Where(p => p.Id == productId).Select(p => p.Stock.Value).SingleAsync());

    private async Task<List<OrderEventType>> EmailsOfAsync(Guid orderId)
    {
        var payloads = await factory.WithServiceAsync<IRepository<OutboxMessage>, IReadOnlyList<string>>(r =>
            r.GetAsync(m => m.Payload, filter: m => m.Type == OrderEventMessage.MessageType));
        return [.. payloads.Select(OrderEventMessage.Deserialize).Where(m => m.OrderId == orderId).Select(m => m.Type).Order()];
    }

    private async Task AssertStateAsync(Guid orderId, OrderStatus order, PaymentStatus payment)
    {
        var stored = await LoadAsync(orderId);
        Assert.Equal((order, payment), (stored.Status, stored.Payment!.Status));
    }

    [Fact]
    public async Task A_customer_pays_and_the_order_is_placed()
    {
        var purchase = await ApprovedAsync();
        Assert.Empty(await EmailsOfAsync(purchase.OrderId));

        Assert.True((await ConfirmAsync(purchase)).IsSuccess);

        await AssertStateAsync(purchase.OrderId, OrderStatus.Placed, PaymentStatus.Completed);
        Assert.Equal([OrderEventType.Placed], await EmailsOfAsync(purchase.OrderId));
        Assert.Equal(InitialStock - 2, await StockOfAsync(purchase.ProductId));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_connection_that_breaks_after_the_money_was_taken_loses_nothing(bool commitHappened)
    {
        var purchase = await ApprovedAsync();
        var fault = commitHappened ? factory.DatabaseFaults.LoseCommitAnswer() : factory.DatabaseFaults.FailBeforeCommit();

        var confirmed = await ConfirmAsync(purchase);

        Assert.True(fault.Fired);
        Assert.True(confirmed.IsSuccess, confirmed.IsFailure ? confirmed.Error.Message : null);
        await AssertStateAsync(purchase.OrderId, OrderStatus.Placed, PaymentStatus.Completed);
        Assert.Equal([OrderEventType.Placed], await EmailsOfAsync(purchase.OrderId));
    }

    [Fact]
    public async Task The_return_page_and_the_background_work_at_once_place_the_order_once()
    {
        var purchase = await ApprovedAsync();
        await MakeOverdueAsync(purchase.OrderId);
        var fault = factory.DatabaseFaults.RunBeforeUpdateOf("Payments", FinishOpenAsync);

        var confirmed = await ConfirmAsync(purchase);

        Assert.True(fault.Fired);
        Assert.True(confirmed.IsSuccess, confirmed.IsFailure ? confirmed.Error.Message : null);
        await AssertStateAsync(purchase.OrderId, OrderStatus.Placed, PaymentStatus.Completed);
        Assert.Equal([OrderEventType.Placed], await EmailsOfAsync(purchase.OrderId));
        Assert.Equal(1, purchase.AtBank.Captures);
    }

    [Fact]
    public async Task A_cancel_while_the_bank_takes_the_money_sends_it_back()
    {
        var purchase = await ApprovedAsync();
        purchase.AtBank.BeforeCaptureAnswer = async () => Assert.True(
            (await factory.WithServiceAsync<IOrderService, Result>(s => s.CancelAsync(purchase.UserId, purchase.OrderId))).IsSuccess);

        var confirmed = await ConfirmAsync(purchase);

        Assert.Equal(PaymentErrors.OrderCancelled, confirmed.Error);
        await AssertStateAsync(purchase.OrderId, OrderStatus.Cancelled, PaymentStatus.Refunded);
        Assert.Equal(60m, purchase.AtBank.Refunded);
        Assert.Equal([OrderEventType.Cancelled, OrderEventType.PaymentReturned], await EmailsOfAsync(purchase.OrderId));
        Assert.Equal(InitialStock, await StockOfAsync(purchase.ProductId));
    }

    [Fact]
    public async Task A_cancel_between_reading_and_saving_the_order_does_not_keep_the_money()
    {
        var purchase = await ApprovedAsync();
        var fault = factory.DatabaseFaults.RunBeforeUpdateOf("Payments", () =>
            factory.WithServiceAsync<IOrderService, Result>(s => s.CancelAsync(purchase.UserId, purchase.OrderId)));

        var confirmed = await ConfirmAsync(purchase);

        Assert.True(fault.Fired);
        Assert.Equal(PaymentErrors.OrderCancelled, confirmed.Error);
        await AssertStateAsync(purchase.OrderId, OrderStatus.Cancelled, PaymentStatus.Refunded);
        Assert.Equal(InitialStock, await StockOfAsync(purchase.ProductId));
    }

    [Fact]
    public async Task Cancelling_a_paid_order_gives_back_the_money_and_the_stock()
    {
        var purchase = await ApprovedAsync();
        await ConfirmAsync(purchase);

        var cancelled = await factory.WithServiceAsync<IOrderAdminService, Result>(s => s.CancelAsync(purchase.OrderId));

        Assert.True(cancelled.IsSuccess);
        await AssertStateAsync(purchase.OrderId, OrderStatus.Cancelled, PaymentStatus.Refunded);
        Assert.Equal(60m, purchase.AtBank.Refunded);
        Assert.Equal(InitialStock, await StockOfAsync(purchase.ProductId));
    }

    [Fact]
    public async Task Two_tabs_that_start_the_payment_lead_to_the_same_purchase()
    {
        var (userId, orderId, _) = await CheckoutAsync();

        var tabs = await Task.WhenAll(StartAsync(userId, orderId), StartAsync(userId, orderId));

        Assert.All(tabs, t => Assert.True(t.IsSuccess, t.IsFailure ? t.Error.Message : null));
        Assert.Equal(tabs[0].Value, tabs[1].Value);
        Assert.Equal(tabs[0].Value, (await LoadAsync(orderId)).Payment!.ApprovalUrl);
    }

    [Fact]
    public async Task After_a_declined_card_another_one_pays_the_order()
    {
        var first = await WithDeclinedCardAsync();
        Assert.Equal(PaymentErrors.CardDeclined, (await ConfirmAsync(first)).Error);

        var tabs = await Task.WhenAll(StartCardAsync(first.UserId, first.OrderId), StartCardAsync(first.UserId, first.OrderId));
        Assert.Equal(tabs[0].Value, tabs[1].Value);
        Assert.NotEqual(first.AtBank.Reference, tabs[0].Value);
        factory.Bank.FindPurchase(tabs[0].Value)!.Approve();

        Assert.True((await ConfirmAsync(first)).IsSuccess);
        await AssertStateAsync(first.OrderId, OrderStatus.Placed, PaymentStatus.Completed);
        Assert.Equal([OrderEventType.Placed], await EmailsOfAsync(first.OrderId));
    }

    [Fact]
    public async Task Two_tabs_that_hear_of_a_declined_card_at_once_count_it_once()
    {
        var purchase = await WithDeclinedCardAsync();
        // Both have the bank's answer before either writes it down.
        var (arrived, bothArrived) = (0, new TaskCompletionSource());
        purchase.AtBank.BeforeCaptureAnswer = () =>
        {
            if (Interlocked.Increment(ref arrived) == 2)
                bothArrived.SetResult();
            return Task.WhenAny(bothArrived.Task, Task.Delay(TimeSpan.FromSeconds(5)));
        };

        var tabs = await Task.WhenAll(ConfirmAsync(purchase), ConfirmAsync(purchase));

        Assert.All(tabs, t => Assert.Equal(PaymentErrors.CardDeclined, t.Error));
        Assert.Equal(1, (await LoadAsync(purchase.OrderId)).Payment!.DeclinedCards);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_connection_that_breaks_while_a_declined_card_is_written_down_counts_it_once(bool commitHappened)
    {
        var purchase = await WithDeclinedCardAsync();
        var fault = commitHappened ? factory.DatabaseFaults.LoseCommitAnswer() : factory.DatabaseFaults.FailBeforeCommit();

        Assert.Equal(PaymentErrors.CardDeclined, (await ConfirmAsync(purchase)).Error);

        Assert.True(fault.Fired);
        Assert.Equal(1, (await LoadAsync(purchase.OrderId)).Payment!.DeclinedCards);
    }

    [Fact]
    public async Task An_order_not_paid_in_time_is_cancelled_and_its_stock_is_for_sale()
    {
        var (userId, orderId, productId) = await CheckoutAsync();
        await StartAsync(userId, orderId);
        await FinishOpenAsync();
        await AssertStateAsync(orderId, OrderStatus.AwaitingPayment, PaymentStatus.Started);

        await MakeOverdueAsync(orderId);
        await FinishOpenAsync();

        await AssertStateAsync(orderId, OrderStatus.Cancelled, PaymentStatus.Expired);
        Assert.Equal(InitialStock, await StockOfAsync(productId));
        Assert.Equal([OrderEventType.PaymentExpired], await EmailsOfAsync(orderId));
    }
}
