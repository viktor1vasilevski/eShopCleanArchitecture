using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Diagnostics;
using eShopMonolith.Application.Messaging;
using eShopMonolith.Application.Requests.Payment;
using eShopMonolith.Application.Responses.Payment;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;
using static eShopMonolith.Application.Tests.Services.PaymentTestShop;

namespace eShopMonolith.Application.Tests.Services;

/// <summary>The customer types a card in the shop. The bank may say no, and then another card may be tried.</summary>
public sealed class CardPaymentServiceTests : IDisposable
{
    private readonly PaymentTestShop _shop = new();

    public void Dispose() => _shop.Dispose();

    /// <summary>The customer typed a card the bank will decline, and the shop asked for the money.</summary>
    private async Task<Result> TryDeclinedCardAsync(Order order)
    {
        Assert.True((await _shop.Payments.StartCardAsync(UserId, order.Id, Links)).IsSuccess);
        var purchase = _shop.Bank.PurchaseOf(order.Payment!.Id, order.Payment.DeclinedCards + 1);
        purchase.CaptureResult = ProviderPaymentStatus.Declined;
        purchase.Approve();
        return await _shop.Payments.ConfirmAsync(UserId, order.Id);
    }

    // ---- The card page ----

    [Fact]
    public async Task Starting_by_card_twice_is_one_purchase()
    {
        var order = _shop.PlaceOnline(channel: PaymentChannel.Card);

        var first = await _shop.Payments.StartCardAsync(UserId, order.Id, Links);
        var again = await _shop.Payments.StartCardAsync(UserId, order.Id, Links);

        var purchase = _shop.Bank.PurchaseOf(order.Payment!.Id);
        Assert.Equal((purchase.Reference, purchase.Reference), (first.Value, again.Value));
        Assert.Equal((purchase.Reference, 60m), (order.Payment.ProviderReference, purchase.Amount));
        Assert.Equal(1, _shop.Bank.PurchaseCount);
    }

    [Fact]
    public async Task A_confirmed_card_pays_the_order()
    {
        var (order, purchase) = await _shop.StartCardAsync();
        purchase.Approve();

        Assert.True((await _shop.Payments.ConfirmAsync(UserId, order.Id)).IsSuccess);

        Assert.Equal((OrderStatus.Placed, PaymentStatus.Completed), StateOf(order));
        Assert.Equal((1, 0), (purchase.Captures, order.Payment!.DeclinedCards));
        Assert.Equal([OrderEventType.Placed], _shop.Emails);
    }

    [Fact]
    public async Task An_order_is_paid_the_way_it_was_chosen_at_checkout()
    {
        // Two open purchases for one order could both be paid.
        var byCard = _shop.PlaceOnline(channel: PaymentChannel.Card);
        var onPage = _shop.PlaceOnline();

        Assert.Equal(PaymentErrors.OtherWayToPay, (await _shop.Payments.StartAsync(UserId, byCard.Id, Links)).Error);
        Assert.Equal(PaymentErrors.OtherWayToPay, (await _shop.Payments.StartCardAsync(UserId, onPage.Id, Links)).Error);

        Assert.Equal(0, _shop.Bank.PurchaseCount);
    }

    [Fact]
    public async Task The_card_page_opens_only_for_the_customers_own_unpaid_order()
    {
        var cancelled = _shop.PlaceOnline(channel: PaymentChannel.Card);
        cancelled.Cancel();
        var (paid, purchase) = await _shop.StartCardAsync();
        purchase.Approve();
        await _shop.Payments.ConfirmAsync(UserId, paid.Id);
        var open = _shop.PlaceOnline(channel: PaymentChannel.Card);

        Assert.Equal(PaymentErrors.OrderCancelled, (await _shop.Payments.StartCardAsync(UserId, cancelled.Id, Links)).Error);
        Assert.Equal(PaymentErrors.AlreadyPaid, (await _shop.Payments.StartCardAsync(UserId, paid.Id, Links)).Error);
        Assert.Equal(OrderErrors.NotFound, (await _shop.Payments.StartCardAsync("user-bob", open.Id, Links)).Error);
        _shop.Bank.IsEnabled = false;
        Assert.Equal(PaymentErrors.NotAvailable, (await _shop.Payments.StartCardAsync(UserId, open.Id, Links)).Error);
    }

    // ---- The bank says no ----

    [Fact]
    public async Task A_declined_card_charges_nothing_and_another_one_can_pay()
    {
        using var payments = new MetricCollector<long>(_shop.Meters, ShopTelemetry.Name, "shop.payments");
        var order = _shop.PlaceOnline(channel: PaymentChannel.Card);

        var declined = await TryDeclinedCardAsync(order);

        Assert.Equal(PaymentErrors.CardDeclined, declined.Error);
        Assert.Equal((OrderStatus.AwaitingPayment, PaymentStatus.Started), StateOf(order));
        Assert.Empty(_shop.Emails);
        Assert.Equal(PaymentOutcomes.Declined, Assert.Single(payments.GetMeasurementSnapshot()).Tags["outcome"]);

        // The bank takes no other card for the first purchase.
        await _shop.Payments.StartCardAsync(UserId, order.Id, Links);
        var second = _shop.Bank.PurchaseOf(order.Payment!.Id, attempt: 2);
        second.Approve();

        Assert.True((await _shop.Payments.ConfirmAsync(UserId, order.Id)).IsSuccess);
        Assert.Equal(second.CaptureReference, order.Payment.CaptureReference);
        Assert.Equal(1, order.Payment.DeclinedCards);
    }

    [Fact]
    public async Task A_decline_whose_answer_was_lost_is_found_with_the_next_question()
    {
        var (order, purchase) = await _shop.StartCardAsync();
        purchase.CaptureResult = ProviderPaymentStatus.Declined;
        purchase.LosesCaptureAnswer = true;
        purchase.Approve();
        Assert.Equal(PaymentErrors.ProviderUnavailable, (await _shop.Payments.ConfirmAsync(UserId, order.Id)).Error);

        Assert.Equal(PaymentErrors.CardDeclined, (await _shop.Payments.ConfirmAsync(UserId, order.Id)).Error);

        Assert.Equal(1, order.Payment!.DeclinedCards);
    }

    [Fact]
    public async Task Two_tabs_that_hear_of_the_same_decline_count_it_once()
    {
        using var payments = new MetricCollector<long>(_shop.Meters, ShopTelemetry.Name, "shop.payments");
        var (order, purchase) = await _shop.StartCardAsync();
        purchase.CaptureResult = ProviderPaymentStatus.Declined;
        purchase.Approve();
        Result? other = null;
        purchase.BeforeCaptureAnswer = async () => other = await _shop.Payments.ConfirmAsync(UserId, order.Id);

        var first = await _shop.Payments.ConfirmAsync(UserId, order.Id);

        Assert.Equal((PaymentErrors.CardDeclined, PaymentErrors.CardDeclined), (first.Error, other!.Error));
        Assert.Equal(1, order.Payment!.DeclinedCards);
        Assert.Single(payments.GetMeasurementSnapshot());
    }

    [Fact]
    public async Task After_too_many_declined_cards_the_bank_is_not_asked_again()
    {
        var order = _shop.PlaceOnline(channel: PaymentChannel.Card);
        for (var card = 1; card < Payment.MaxDeclinedCards; card++)
            Assert.Equal(PaymentErrors.CardDeclined, (await TryDeclinedCardAsync(order)).Error);

        // The last one must not promise another try.
        Assert.Equal(PaymentErrors.TooManyDeclinedCards, (await TryDeclinedCardAsync(order)).Error);
        Assert.Equal(PaymentErrors.TooManyDeclinedCards, (await _shop.Payments.StartCardAsync(UserId, order.Id, Links)).Error);
        Assert.Equal(PaymentErrors.TooManyDeclinedCards, (await _shop.Payments.ConfirmAsync(UserId, order.Id)).Error);

        Assert.Equal(Payment.MaxDeclinedCards, _shop.Bank.PurchaseCount);
    }

    // ---- Nobody comes back ----

    [Fact]
    public async Task A_confirmed_card_is_charged_although_the_customer_closed_the_browser()
    {
        var (order, purchase) = await _shop.StartCardAsync(Now.AddMinutes(-61));
        purchase.Approve();

        await _shop.Processor.FinishOpenAsync();

        Assert.Equal((OrderStatus.Placed, PaymentStatus.Completed), StateOf(order));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_declined_or_never_typed_card_ends_the_order_in_one_round(bool declined)
    {
        var (order, purchase) = await _shop.StartCardAsync(Now.AddMinutes(-61));
        purchase.CaptureResult = ProviderPaymentStatus.Declined;
        if (declined)
            purchase.Approve();

        await _shop.Processor.FinishOpenAsync();

        Assert.Equal((OrderStatus.Cancelled, PaymentStatus.Expired), StateOf(order));
        Assert.Equal(InitialStock, _shop.Icon.Stock.Value);
        Assert.Equal([OrderEventType.PaymentExpired], _shop.Emails);
    }

    [Fact]
    public async Task The_banks_message_about_a_declined_card_need_not_be_repeated()
    {
        var (order, purchase) = await _shop.StartCardAsync();
        purchase.CaptureResult = ProviderPaymentStatus.Declined;
        purchase.Approve();
        _shop.Reader.Answer = Result.Success<string?>(purchase.Reference);

        var handled = await _shop.Notifications.HandleAsync(new PaymentNotification(new Dictionary<string, string>(), "{}"u8.ToArray()));

        Assert.True(handled.IsSuccess);
        Assert.Equal(1, order.Payment!.DeclinedCards);
    }
}
