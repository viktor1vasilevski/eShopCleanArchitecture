using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Diagnostics;
using eShopMonolith.Application.Messaging;
using eShopMonolith.Application.Responses.Payment;
using eShopMonolith.Domain.Enums;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;
using static eShopMonolith.Application.Tests.Services.PaymentTestShop;

namespace eShopMonolith.Application.Tests.Services;

/// <summary>What the customer does: go to the bank, come back, or not.</summary>
public sealed class PaymentServiceTests : IDisposable
{
    private readonly PaymentTestShop _shop = new();

    public void Dispose() => _shop.Dispose();

    // ---- Going to the bank ----

    [Fact]
    public async Task Starting_a_payment_sends_the_customer_to_the_bank()
    {
        var order = _shop.PlaceOnline();

        var address = await _shop.Payments.StartAsync(UserId, order.Id, Links);

        var purchase = _shop.Bank.PurchaseOf(order.Payment!.Id);
        Assert.Equal($"https://bank.test/pay/{purchase.Reference}", address.Value);
        Assert.Equal(purchase.Reference, order.Payment.ProviderReference);
        Assert.Equal(60m, purchase.Amount);
        Assert.Equal((OrderStatus.AwaitingPayment, PaymentStatus.Started), StateOf(order));
    }

    [Fact]
    public async Task Starting_again_leads_to_the_same_purchase()
    {
        var (order, purchase) = await _shop.StartAsync();

        var again = await _shop.Payments.StartAsync(UserId, order.Id, Links);

        Assert.EndsWith(purchase.Reference, again.Value, StringComparison.Ordinal);
        Assert.Equal(1, _shop.Bank.PurchaseCount);
    }

    [Fact]
    public async Task When_the_bank_does_not_answer_the_order_stays_and_can_be_paid_later()
    {
        var order = _shop.PlaceOnline();
        _shop.Bank.StartError = PaymentErrors.ProviderUnavailable;

        var failed = await _shop.Payments.StartAsync(UserId, order.Id, Links);

        Assert.Equal(PaymentErrors.ProviderUnavailable, failed.Error);
        Assert.Equal((OrderStatus.AwaitingPayment, PaymentStatus.Started), StateOf(order));

        _shop.Bank.StartError = null;
        Assert.True((await _shop.Payments.StartAsync(UserId, order.Id, Links)).IsSuccess);
    }

    [Fact]
    public async Task An_order_cancelled_while_the_bank_was_asked_is_not_paid_any_more()
    {
        var order = _shop.PlaceOnline();
        _shop.Bank.BeforeStartAnswer = () =>
        {
            order.Cancel();
            return Task.CompletedTask;
        };

        var started = await _shop.Payments.StartAsync(UserId, order.Id, Links);

        Assert.Equal(PaymentErrors.OrderCancelled, started.Error);
    }

    [Fact]
    public async Task A_paid_order_cannot_be_paid_again()
    {
        var (order, _) = await _shop.PayAsync();

        var again = await _shop.Payments.StartAsync(UserId, order.Id, Links);

        Assert.Equal(PaymentErrors.AlreadyPaid, again.Error);
    }

    [Fact]
    public async Task Somebody_elses_payment_is_not_found()
    {
        var (order, purchase) = await _shop.StartAsync();
        purchase.Approve();

        Assert.Equal(OrderErrors.NotFound, (await _shop.Payments.StartAsync("user-bob", order.Id, Links)).Error);
        Assert.Equal(OrderErrors.NotFound, (await _shop.Payments.ConfirmAsync("user-bob", order.Id)).Error);
        Assert.Equal(0, purchase.Captures);
    }

    [Fact]
    public async Task Without_a_bank_nothing_is_offered()
    {
        var order = _shop.PlaceOnline();
        _shop.Bank.IsEnabled = false;

        Assert.False(_shop.Payments.IsAvailable);
        Assert.Equal(PaymentErrors.NotAvailable, (await _shop.Payments.StartAsync(UserId, order.Id, Links)).Error);
        Assert.Equal(PaymentErrors.NotAvailable, (await _shop.Payments.ConfirmAsync(UserId, order.Id)).Error);
    }

    // ---- Coming back ----

    [Fact]
    public async Task Coming_back_with_an_approved_payment_takes_the_money_and_places_the_order()
    {
        using var placed = new MetricCollector<long>(_shop.Meters, ShopTelemetry.Name, "shop.orders.placed");
        using var payments = new MetricCollector<long>(_shop.Meters, ShopTelemetry.Name, "shop.payments");
        var (order, purchase) = await _shop.StartAsync();
        purchase.Approve();

        var paid = await _shop.Payments.ConfirmAsync(UserId, order.Id);

        Assert.True(paid.IsSuccess);
        Assert.Equal((OrderStatus.Placed, PaymentStatus.Completed), StateOf(order));
        Assert.Equal(purchase.CaptureReference, order.Payment!.CaptureReference);
        Assert.Equal(1, purchase.Captures);
        Assert.Single(placed.GetMeasurementSnapshot());
        Assert.Equal(PaymentOutcomes.Completed, Assert.Single(payments.GetMeasurementSnapshot()).Tags["outcome"]);

        var email = OrderEventMessage.Deserialize(Assert.Single(_shop.Outbox.Items).Payload);
        Assert.Equal((OrderEventType.Placed, true), (email.Type, email.Paid));
    }

    [Fact]
    public async Task Coming_back_without_paying_changes_nothing()
    {
        // The return address can be typed by anybody: only the bank's answer counts.
        var (order, purchase) = await _shop.StartAsync();

        var confirmed = await _shop.Payments.ConfirmAsync(UserId, order.Id);

        Assert.Equal(PaymentErrors.NotPaid, confirmed.Error);
        Assert.Equal((OrderStatus.AwaitingPayment, PaymentStatus.Started), StateOf(order));
        Assert.Equal(0, purchase.Captures);
        Assert.Empty(_shop.Emails);
    }

    [Fact]
    public async Task A_payment_that_never_reached_the_bank_is_not_paid()
    {
        var order = _shop.PlaceOnline();

        Assert.Equal(PaymentErrors.NotPaid, (await _shop.Payments.ConfirmAsync(UserId, order.Id)).Error);
    }

    [Fact]
    public async Task Opening_the_return_page_twice_takes_the_money_once_and_sends_one_email()
    {
        var (order, purchase) = await _shop.PayAsync();

        var again = await _shop.Payments.ConfirmAsync(UserId, order.Id);

        Assert.True(again.IsSuccess);
        Assert.Equal(1, purchase.Captures);
        Assert.Single(_shop.Emails);
    }

    [Fact]
    public async Task A_lost_answer_is_asked_for_again_and_the_money_is_taken_once()
    {
        var (order, purchase) = await _shop.StartAsync();
        purchase.Approve();
        purchase.LosesCaptureAnswer = true;

        var unanswered = await _shop.Payments.ConfirmAsync(UserId, order.Id);

        Assert.Equal(PaymentErrors.ProviderUnavailable, unanswered.Error);
        Assert.Equal((OrderStatus.AwaitingPayment, PaymentStatus.Started), StateOf(order));

        Assert.True((await _shop.Payments.ConfirmAsync(UserId, order.Id)).IsSuccess);
        Assert.Equal((OrderStatus.Placed, PaymentStatus.Completed), StateOf(order));
        Assert.Equal(1, purchase.Captures);
    }

    [Fact]
    public async Task A_payment_the_bank_still_checks_keeps_the_order_waiting()
    {
        var (order, purchase) = await _shop.StartAsync();
        purchase.CaptureResult = ProviderPaymentStatus.Pending;
        purchase.Approve();

        var confirmed = await _shop.Payments.ConfirmAsync(UserId, order.Id);

        Assert.Equal(PaymentErrors.Pending, confirmed.Error);
        Assert.Equal((OrderStatus.AwaitingPayment, PaymentStatus.Started), StateOf(order));
    }

    [Fact]
    public async Task A_card_declined_on_the_banks_own_page_is_the_banks_business()
    {
        // There the customer chooses another card or gives up; the shop only sees that nothing was paid.
        var (order, purchase) = await _shop.StartAsync();
        purchase.CaptureResult = ProviderPaymentStatus.Declined;
        purchase.Approve();

        Assert.Equal(PaymentErrors.NotPaid, (await _shop.Payments.ConfirmAsync(UserId, order.Id)).Error);

        Assert.Equal((purchase.Reference, 0), (order.Payment!.ProviderReference, order.Payment.DeclinedCards));
        Assert.Empty(_shop.LoggedWarnings);
    }

    [Fact]
    public async Task The_wrong_amount_does_not_pay_the_order_and_raises_an_alarm()
    {
        var (order, purchase) = await _shop.StartAsync();
        purchase.Amount = 1m;
        purchase.Approve();

        var confirmed = await _shop.Payments.ConfirmAsync(UserId, order.Id);

        Assert.Equal(PaymentErrors.AmountMismatch, confirmed.Error);
        Assert.Equal((OrderStatus.AwaitingPayment, PaymentStatus.NeedsReview), StateOf(order));
        Assert.Equal(purchase.CaptureReference, order.Payment!.CaptureReference);
        Assert.Empty(_shop.Emails);
        Assert.Contains(order.Id.ToString(), Assert.Single(_shop.LoggedErrors).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task After_the_wrong_amount_the_customer_cannot_pay_again_and_the_alarm_is_not_repeated()
    {
        var (order, purchase) = await _shop.StartAsync();
        purchase.Amount = 1m;
        purchase.Approve();
        await _shop.Payments.ConfirmAsync(UserId, order.Id);

        var confirmed = await _shop.Payments.ConfirmAsync(UserId, order.Id);
        var started = await _shop.Payments.StartAsync(UserId, order.Id, Links);

        Assert.Equal(PaymentErrors.AmountMismatch, confirmed.Error);
        Assert.Equal(PaymentErrors.AmountMismatch, started.Error);
        Assert.Single(_shop.LoggedErrors);
    }

    // ---- The order was cancelled meanwhile ----

    [Fact]
    public async Task After_a_cancel_the_money_is_not_taken()
    {
        var (order, purchase) = await _shop.StartAsync();
        purchase.Approve();
        order.Cancel();

        var confirmed = await _shop.Payments.ConfirmAsync(UserId, order.Id);

        Assert.Equal(PaymentErrors.OrderCancelled, confirmed.Error);
        Assert.Equal(0, purchase.Captures);
    }

    [Fact]
    public async Task Money_that_crosses_with_a_cancel_goes_straight_back_and_the_customer_is_told()
    {
        var (order, purchase) = await _shop.StartAsync();
        purchase.Approve();
        purchase.BeforeCaptureAnswer = () =>
        {
            order.Cancel();
            return Task.CompletedTask;
        };

        var confirmed = await _shop.Payments.ConfirmAsync(UserId, order.Id);

        Assert.Equal(PaymentErrors.OrderCancelled, confirmed.Error);
        Assert.Equal((OrderStatus.Cancelled, PaymentStatus.Refunded), StateOf(order));
        Assert.Equal(60m, purchase.Refunded);
        Assert.Equal([OrderEventType.PaymentReturned], _shop.Emails);
        Assert.Equal(InitialStock, _shop.Icon.Stock.Value);
    }
}
