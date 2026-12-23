using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Messaging;
using eShopMonolith.Application.Responses.Order;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Application.Services;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using static eShopMonolith.Application.Tests.Services.PaymentTestShop;

namespace eShopMonolith.Application.Tests.Services;

/// <summary>Cancelling an online order, by the customer or an admin: what was paid goes back.</summary>
public sealed class OrderCancelRefundTests : IDisposable
{
    private readonly PaymentTestShop _shop = new();

    public void Dispose() => _shop.Dispose();

    private OrderService Customer => new(_shop.Orders, _shop.Events, _shop.Refunder, _shop.UnitOfWork, _shop.Meters.Metrics);

    private OrderAdminService Admin => new(_shop.Orders, _shop.Events, _shop.Refunder, _shop.UnitOfWork, _shop.Meters.Metrics);

    private Task<Result> CancelAsync(Order order, bool byAdmin) =>
        byAdmin ? Admin.CancelAsync(order.Id) : Customer.CancelAsync(UserId, order.Id);

    private OrderEventMessage LastEmail => OrderEventMessage.Deserialize(_shop.Outbox.Items[^1].Payload);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_paid_order_is_refunded_right_away(bool byAdmin)
    {
        var (order, purchase) = await _shop.PayAsync();

        var cancelled = await CancelAsync(order, byAdmin);

        Assert.True(cancelled.IsSuccess);
        Assert.Equal((OrderStatus.Cancelled, PaymentStatus.Refunded), StateOf(order));
        Assert.Equal(60m, purchase.Refunded);
        Assert.Equal((OrderEventType.Cancelled, true), (LastEmail.Type, LastEmail.Paid));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_cancel_counts_even_when_the_bank_does_not_answer(bool byAdmin)
    {
        var (order, purchase) = await _shop.PayAsync();
        purchase.Error = PaymentErrors.ProviderUnavailable;

        var cancelled = await CancelAsync(order, byAdmin);

        Assert.True(cancelled.IsSuccess);
        Assert.Equal((OrderStatus.Cancelled, PaymentStatus.RefundPending), StateOf(order));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_cancel_that_is_not_saved_refunds_nothing(bool byAdmin)
    {
        var (order, purchase) = await _shop.PayAsync();
        _shop.UnitOfWork.NextResult = Result.Failure(CommonErrors.ConcurrencyConflict);

        Assert.True((await CancelAsync(order, byAdmin)).IsFailure);

        Assert.Equal(0m, purchase.Refunded);
    }

    [Fact]
    public async Task An_unpaid_order_is_cancelled_without_talking_about_a_refund()
    {
        var (order, purchase) = await _shop.StartAsync();

        Assert.True((await CancelAsync(order, byAdmin: false)).IsSuccess);

        Assert.Equal(OrderStatus.Cancelled, order.Status);
        Assert.Equal(0m, purchase.Refunded);
        Assert.False(LastEmail.Paid);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Cancelling_after_the_wrong_amount_does_not_say_that_nothing_was_charged(bool byAdmin)
    {
        var (order, purchase) = await _shop.StartAsync();
        purchase.Amount = 1m;
        purchase.Approve();
        await _shop.Payments.ConfirmAsync(PaymentTestShop.UserId, order.Id);

        Assert.True((await CancelAsync(order, byAdmin)).IsSuccess);

        Assert.Equal(0m, purchase.Refunded);
        var text = OrderEmailComposer.Compose(LastEmail).Body;
        Assert.Contains("does not match the order", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Nothing will be charged", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_shipping_email_of_a_paid_order_does_not_ask_for_money()
    {
        var (order, _) = await _shop.PayAsync();

        Assert.True((await Admin.ShipAsync(order.Id)).IsSuccess);

        Assert.Equal((OrderEventType.Shipped, true), (LastEmail.Type, LastEmail.Paid));
    }

    [Theory]
    [InlineData(OrderStatus.AwaitingPayment, true)]
    [InlineData(OrderStatus.Placed, true)]
    [InlineData(OrderStatus.Shipped, false)]
    [InlineData(OrderStatus.Delivered, false)]
    [InlineData(OrderStatus.Cancelled, false)]
    public void The_page_offers_to_cancel_what_the_order_allows(OrderStatus status, bool expected) =>
        Assert.Equal(expected, new OrderDetailsResponse(
            Guid.NewGuid(), "2026-001000", Now, null, status, 60m, UserId,
            new DeliveryAddressResponse("Ana", "Main 1", "Skopje", "1000", "MK", "070"), [], PaymentMethod.OnDelivery, null).CanBeCancelled);
}
