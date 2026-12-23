using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Diagnostics;
using eShopMonolith.Application.Messaging;
using eShopMonolith.Application.Responses.Payment;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;
using static eShopMonolith.Application.Tests.Services.PaymentTestShop;

namespace eShopMonolith.Application.Tests.Services;

/// <summary>What happens to payments nobody comes back for.</summary>
public sealed class PaymentProcessorTests : IDisposable
{
    private static readonly DateTime LongAgo = Now.AddMinutes(-61);

    private readonly PaymentTestShop _shop = new();

    public void Dispose() => _shop.Dispose();

    // ---- The hour is over ----

    [Fact]
    public async Task An_unpaid_order_is_cancelled_after_the_hold_time_and_the_stock_is_for_sale_again()
    {
        using var changes = new MetricCollector<long>(_shop.Meters, ShopTelemetry.Name, "shop.orders.status_changes");
        var (order, purchase) = await _shop.StartAsync(LongAgo);

        await _shop.Processor.FinishOpenAsync();

        Assert.Equal((OrderStatus.Cancelled, PaymentStatus.Expired), StateOf(order));
        Assert.Equal(InitialStock, _shop.Icon.Stock.Value);
        Assert.Equal([OrderEventType.PaymentExpired], _shop.Emails);
        Assert.Equal(0, purchase.Captures);
        Assert.Equal(OrderChangedBy.System, Assert.Single(changes.GetMeasurementSnapshot()).Tags["changed_by"]);
    }

    [Fact]
    public async Task Before_the_hold_time_nothing_is_touched()
    {
        var (order, _) = await _shop.StartAsync(Now.AddMinutes(-59));

        await _shop.Processor.FinishOpenAsync();

        Assert.Equal((OrderStatus.AwaitingPayment, PaymentStatus.Started), StateOf(order));
    }

    [Fact]
    public async Task An_order_whose_payment_never_reached_the_bank_expires_too()
    {
        var order = _shop.PlaceOnline(LongAgo);

        await _shop.Processor.FinishOpenAsync();

        Assert.Equal((OrderStatus.Cancelled, PaymentStatus.Expired), StateOf(order));
    }

    [Fact]
    public async Task An_approved_payment_is_taken_not_cancelled()
    {
        // The customer approved and closed the browser: they expect the icon.
        var (order, purchase) = await _shop.StartAsync(LongAgo);
        purchase.Approve();

        await _shop.Processor.FinishOpenAsync();

        Assert.Equal((OrderStatus.Placed, PaymentStatus.Completed), StateOf(order));
        Assert.Equal([OrderEventType.Placed], _shop.Emails);
    }

    [Fact]
    public async Task Money_taken_without_an_answer_is_found()
    {
        var (order, purchase) = await _shop.StartAsync(LongAgo);
        purchase.Approve();
        purchase.LosesCaptureAnswer = true;
        await _shop.Payments.ConfirmAsync(UserId, order.Id);

        await _shop.Processor.FinishOpenAsync();

        Assert.Equal((OrderStatus.Placed, PaymentStatus.Completed), StateOf(order));
        Assert.Equal(1, purchase.Captures);
    }

    [Fact]
    public async Task A_payment_the_bank_still_checks_does_not_expire()
    {
        var (order, purchase) = await _shop.StartAsync(LongAgo);
        purchase.CaptureResult = ProviderPaymentStatus.Pending;
        purchase.Approve();

        await _shop.Processor.FinishOpenAsync();
        Assert.Equal((OrderStatus.AwaitingPayment, PaymentStatus.Started), StateOf(order));

        purchase.Complete();
        await _shop.Processor.FinishOpenAsync();
        Assert.Equal((OrderStatus.Placed, PaymentStatus.Completed), StateOf(order));
    }

    [Fact]
    public async Task Without_an_answer_nothing_is_cancelled_and_the_bank_is_left_alone()
    {
        var (first, unreachable) = await _shop.StartAsync(LongAgo);
        var (second, _) = await _shop.StartAsync(LongAgo);
        unreachable.Error = PaymentErrors.ProviderUnavailable;

        await _shop.Processor.FinishOpenAsync();

        Assert.Equal(OrderStatus.AwaitingPayment, first.Status);
        Assert.Equal(OrderStatus.AwaitingPayment, second.Status);
    }

    [Fact]
    public async Task One_payment_the_bank_refuses_does_not_hold_up_the_others()
    {
        var (refused, purchase) = await _shop.StartAsync(LongAgo);
        var (other, _) = await _shop.StartAsync(LongAgo);
        purchase.Error = PaymentErrors.ProviderRejected;

        await _shop.Processor.FinishOpenAsync();

        Assert.Equal(OrderStatus.AwaitingPayment, refused.Status);
        Assert.Equal(OrderStatus.Cancelled, other.Status);
    }

    [Fact]
    public async Task The_wrong_amount_raises_one_alarm_not_one_every_round()
    {
        var (order, purchase) = await _shop.StartAsync(LongAgo);
        purchase.Amount = 1m;
        purchase.Approve();

        await _shop.Processor.FinishOpenAsync();
        await _shop.Processor.FinishOpenAsync();

        Assert.Equal((OrderStatus.AwaitingPayment, PaymentStatus.NeedsReview), StateOf(order));
        Assert.Single(_shop.LoggedErrors);
    }

    [Fact]
    public async Task The_wrong_amount_found_after_a_cancel_is_left_to_a_person()
    {
        var (order, purchase) = await _shop.StartAsync(LongAgo);
        purchase.Amount = 1m;
        purchase.Approve();
        purchase.LosesCaptureAnswer = true;
        await _shop.Payments.ConfirmAsync(UserId, order.Id);
        order.Cancel();

        await _shop.Processor.FinishOpenAsync();
        await _shop.Processor.FinishOpenAsync();

        Assert.Equal((OrderStatus.Cancelled, PaymentStatus.NeedsReview), StateOf(order));
        Assert.Equal(0m, purchase.Refunded);
        Assert.Empty(_shop.Emails);
        Assert.Single(_shop.LoggedErrors);
    }

    // ---- The customer cancelled an order that was not paid ----

    [Fact]
    public async Task The_payment_of_a_cancelled_order_expires_quietly()
    {
        var (order, purchase) = await _shop.StartAsync(LongAgo);
        purchase.Approve();
        order.Cancel();

        await _shop.Processor.FinishOpenAsync();

        Assert.Equal((OrderStatus.Cancelled, PaymentStatus.Expired), StateOf(order));
        Assert.Equal(0, purchase.Captures);
        Assert.Empty(_shop.Emails);
        Assert.Equal(InitialStock, _shop.Icon.Stock.Value);
    }

    [Fact]
    public async Task Money_found_for_a_cancelled_order_goes_back()
    {
        var (order, purchase) = await _shop.StartAsync(LongAgo);
        purchase.Approve();
        purchase.LosesCaptureAnswer = true;
        await _shop.Payments.ConfirmAsync(UserId, order.Id);
        order.Cancel();

        await _shop.Processor.FinishOpenAsync();

        Assert.Equal((OrderStatus.Cancelled, PaymentStatus.Refunded), StateOf(order));
        Assert.Equal(60m, purchase.Refunded);
        Assert.Equal([OrderEventType.PaymentReturned], _shop.Emails);
    }

    // ---- Refunds ----

    private async Task<(Order Order, TestSupport.FakePurchase Purchase)> PaidAndCancelledAsync()
    {
        var (order, purchase) = await _shop.PayAsync();
        order.Cancel();
        return (order, purchase);
    }

    [Fact]
    public async Task A_refund_is_asked_for_until_the_bank_confirms_it()
    {
        using var payments = new MetricCollector<long>(_shop.Meters, ShopTelemetry.Name, "shop.payments");
        var (order, purchase) = await PaidAndCancelledAsync();
        purchase.Error = PaymentErrors.ProviderUnavailable;
        await _shop.Processor.FinishOpenAsync();
        Assert.Equal(PaymentStatus.RefundPending, order.Payment!.Status);

        purchase.Error = null;
        purchase.RefundAnswer = RefundOutcome.Pending;
        await _shop.Processor.FinishOpenAsync();
        Assert.Equal(PaymentStatus.RefundPending, order.Payment.Status);

        purchase.RefundAnswer = RefundOutcome.Refunded;
        await _shop.Processor.FinishOpenAsync();

        Assert.Equal((PaymentStatus.Refunded, Now), (order.Payment.Status, order.Payment.RefundedAtUtc!.Value));
        Assert.Equal(60m, purchase.Refunded);
        Assert.Equal(PaymentOutcomes.Refunded, payments.GetMeasurementSnapshot()[^1].Tags["outcome"]);
    }

    [Fact]
    public async Task A_refund_the_bank_refuses_needs_a_person()
    {
        var (order, purchase) = await PaidAndCancelledAsync();
        purchase.RefundAnswer = RefundOutcome.Refused;

        await _shop.Processor.FinishOpenAsync();

        Assert.Equal(PaymentStatus.RefundFailed, order.Payment!.Status);
        Assert.Contains(order.Id.ToString(), Assert.Single(_shop.LoggedErrors).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_a_bank_the_database_is_not_even_asked()
    {
        var (order, _) = await _shop.StartAsync(LongAgo);
        _shop.Bank.IsEnabled = false;

        await _shop.Processor.FinishOpenAsync();

        Assert.Equal((OrderStatus.AwaitingPayment, PaymentStatus.Started), StateOf(order));
    }

    [Fact]
    public async Task A_failed_save_leaves_the_order_for_the_next_round()
    {
        using var payments = new MetricCollector<long>(_shop.Meters, ShopTelemetry.Name, "shop.payments");
        await _shop.StartAsync(LongAgo);
        _shop.UnitOfWork.NextResult = Result.Failure(CommonErrors.ConcurrencyConflict);

        await _shop.Processor.FinishOpenAsync();

        Assert.Empty(payments.GetMeasurementSnapshot());
    }
}
