using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Domain.Services;
using eShopMonolith.Domain.ValueObjects;

namespace eShopMonolith.Domain.Tests.Entities;

/// <summary>An order paid online: it waits for the money, and money that comes too late goes back.</summary>
public sealed class OrderPaymentTests
{
    private static readonly DateTime Now = new(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Category Icons = Category.Create("Icons", null);
    private static readonly Customer Ana = Customer.Create("user-1", "Ana");

    private readonly Product _icon = Product.Create("Icon", null, 30m, 5, Icons);

    private static DeliveryAddress Address() => DeliveryAddress.Create("Ana", "Main 1", "Skopje", "1000", "North Macedonia", "+389 70 000 000");

    private Order PlaceOnline(int quantity = 2) => Order.PlaceForOnlinePayment(
        "2026-001000", Ana, Address(), [(_icon, quantity, PriceQuote.Regular(_icon.Price.Value))], "Bank", PaymentChannel.ProviderPage);

    private Order PlaceOnDelivery() => Order.Place(
        "2026-001001", Ana, Address(), [(_icon, 1, PriceQuote.Regular(_icon.Price.Value))]);

    private Order PlacePaid()
    {
        var order = PlaceOnline();
        Assert.True(Confirm(order));
        return order;
    }

    private static bool Confirm(Order order, decimal amount = 60m, string currency = "USD") =>
        order.ConfirmPayment("CAPTURE-1", amount, currency, Now);

    private static void AssertRefused(string code, Action action) =>
        Assert.Equal(code, Assert.Throws<DomainException>(action).Code);

    [Fact]
    public void An_online_order_takes_the_stock_and_waits_for_the_money()
    {
        var order = PlaceOnline(quantity: 2);

        Assert.Equal(OrderStatus.AwaitingPayment, order.Status);
        Assert.Equal(PaymentMethod.Online, order.PaymentMethod);
        Assert.Equal(3, _icon.Stock.Value);
        Assert.NotNull(order.Payment);
        Assert.Equal(PaymentStatus.Started, order.Payment.Status);
        Assert.Equal(("Bank", 60m, "USD"), (order.Payment.Provider, order.Payment.Amount, order.Payment.Currency));
    }

    [Fact]
    public void An_order_paid_on_delivery_has_no_payment_and_is_placed_at_once()
    {
        var order = PlaceOnDelivery();

        Assert.Equal((PaymentMethod.OnDelivery, OrderStatus.Placed), (order.PaymentMethod, order.Status));
        Assert.Null(order.Payment);
    }

    [Fact]
    public void An_unpaid_order_cannot_be_shipped_or_anonymised()
    {
        var order = PlaceOnline();

        AssertRefused(DomainErrorCodes.OrderInvalidTransition, order.Ship);
        AssertRefused(DomainErrorCodes.OrderStillOpen, order.Anonymise);
    }

    [Fact]
    public void The_money_makes_it_a_placed_order()
    {
        var order = PlaceOnline();

        Assert.True(Confirm(order));

        Assert.Equal(OrderStatus.Placed, order.Status);
        Assert.Equal(PaymentStatus.Completed, order.Payment!.Status);
        Assert.Equal(("CAPTURE-1", Now), (order.Payment.CaptureReference, order.Payment.CompletedAtUtc));
        order.Ship();
    }

    [Fact]
    public void The_same_money_reported_twice_counts_once()
    {
        var order = PlacePaid();
        order.Ship();

        Assert.False(Confirm(order));

        Assert.Equal(OrderStatus.Shipped, order.Status);
        Assert.Equal(PaymentStatus.Completed, order.Payment!.Status);
    }

    [Theory]
    [InlineData(59.99, "USD")]
    [InlineData(60, "EUR")]
    public void Another_amount_or_currency_does_not_pay_the_order_and_needs_a_person(decimal amount, string currency)
    {
        var order = PlaceOnline();

        Assert.False(Confirm(order, amount, currency));

        Assert.Equal(OrderStatus.AwaitingPayment, order.Status);
        Assert.Equal(PaymentStatus.NeedsReview, order.Payment!.Status);
        // The admin finds the money at the provider by it.
        Assert.Equal("CAPTURE-1", order.Payment.CaptureReference);
        Assert.Null(order.Payment.CompletedAtUtc);
    }

    [Fact]
    public void A_payment_that_needs_a_person_is_not_completed_or_expired_by_the_program()
    {
        var order = PlaceOnline();
        Confirm(order, amount: 1m);

        Assert.False(Confirm(order));
        AssertRefused(DomainErrorCodes.PaymentInvalidTransition, order.ExpirePayment);

        // Refused before anything changed.
        Assert.Equal((OrderStatus.AwaitingPayment, PaymentStatus.NeedsReview), (order.Status, order.Payment!.Status));
        Assert.Equal(3, _icon.Stock.Value);
    }

    [Fact]
    public void Cancelling_an_order_with_the_wrong_amount_gives_the_stock_back_and_asks_for_no_refund()
    {
        var order = PlaceOnline();
        Confirm(order, amount: 1m);

        order.Cancel();

        Assert.Equal((OrderStatus.Cancelled, PaymentStatus.NeedsReview), (order.Status, order.Payment!.Status));
        Assert.Equal(5, _icon.Stock.Value);
    }

    [Fact]
    public void The_wrong_amount_for_an_order_cancelled_meanwhile_needs_a_person_too()
    {
        var order = PlaceOnline();
        order.Cancel();

        Assert.False(Confirm(order, amount: 1m));

        Assert.Equal((OrderStatus.Cancelled, PaymentStatus.NeedsReview), (order.Status, order.Payment!.Status));
    }

    [Fact]
    public void Cancelling_an_unpaid_order_gives_the_stock_back_and_refunds_nothing()
    {
        var order = PlaceOnline();

        order.Cancel();

        Assert.Equal(OrderStatus.Cancelled, order.Status);
        Assert.Equal(5, _icon.Stock.Value);
        // Not Expired yet: the customer may be paying at this very moment.
        Assert.Equal(PaymentStatus.Started, order.Payment!.Status);
    }

    [Fact]
    public void Cancelling_a_paid_order_asks_for_a_refund()
    {
        var order = PlacePaid();

        order.Cancel();

        Assert.Equal(5, _icon.Stock.Value);
        Assert.Equal(PaymentStatus.RefundPending, order.Payment!.Status);
    }

    [Fact]
    public void Money_for_an_order_cancelled_meanwhile_goes_back()
    {
        var order = PlaceOnline();
        order.Cancel();

        Assert.False(Confirm(order));

        Assert.Equal(OrderStatus.Cancelled, order.Status);
        Assert.Equal(PaymentStatus.RefundPending, order.Payment!.Status);
        Assert.Equal("CAPTURE-1", order.Payment.CaptureReference);
        Assert.Equal(5, _icon.Stock.Value);
    }

    [Fact]
    public void An_order_nobody_paid_expires_and_gives_the_stock_back()
    {
        var order = PlaceOnline();

        order.ExpirePayment();

        Assert.Equal(OrderStatus.Cancelled, order.Status);
        Assert.Equal(PaymentStatus.Expired, order.Payment!.Status);
        Assert.Equal(5, _icon.Stock.Value);
    }

    [Fact]
    public void Expiring_after_a_cancel_does_not_give_the_stock_back_twice()
    {
        var order = PlaceOnline();
        order.Cancel();

        order.ExpirePayment();

        Assert.Equal(PaymentStatus.Expired, order.Payment!.Status);
        Assert.Equal(5, _icon.Stock.Value);
    }

    [Fact]
    public void Money_that_comes_after_the_expiry_goes_back()
    {
        var order = PlaceOnline();
        order.ExpirePayment();

        Assert.False(Confirm(order));

        Assert.Equal(PaymentStatus.RefundPending, order.Payment!.Status);
    }

    [Fact]
    public void A_paid_order_does_not_expire()
    {
        var order = PlacePaid();

        AssertRefused(DomainErrorCodes.PaymentInvalidTransition, order.ExpirePayment);

        Assert.Equal(OrderStatus.Placed, order.Status);
        Assert.Equal(3, _icon.Stock.Value);
    }

    [Fact]
    public void A_refund_ends_as_refunded_or_failed()
    {
        var refunded = PlacePaid();
        refunded.Cancel();
        refunded.Payment!.MarkRefunded(Now);
        var refused = PlaceOnline(quantity: 1);
        refused.Cancel();
        refused.ConfirmPayment("CAPTURE-2", 30m, "USD", Now);
        refused.Payment!.MarkRefundFailed();

        Assert.Equal((PaymentStatus.Refunded, Now), (refunded.Payment.Status, refunded.Payment.RefundedAtUtc));
        Assert.Equal(PaymentStatus.RefundFailed, refused.Payment.Status);
    }

    [Fact]
    public void Only_a_pending_refund_can_end()
    {
        var payment = PlacePaid().Payment!;

        AssertRefused(DomainErrorCodes.PaymentInvalidTransition, () => payment.MarkRefunded(Now));
        AssertRefused(DomainErrorCodes.PaymentInvalidTransition, payment.MarkRefundFailed);
    }

    [Fact]
    public void The_provider_s_order_is_recorded_once()
    {
        var payment = PlaceOnline().Payment!;

        payment.RecordStart("ORDER-1", "https://bank.test/pay/1");
        payment.RecordStart("ORDER-1", "https://bank.test/pay/1");

        Assert.Equal(("ORDER-1", "https://bank.test/pay/1"), (payment.ProviderReference, payment.ApprovalUrl));
        // Another one would lose track of the first, which the customer may be paying.
        AssertRefused(DomainErrorCodes.PaymentInvalidTransition, () => payment.RecordStart("ORDER-2", "https://bank.test/pay/2"));
    }

    [Fact]
    public void An_online_order_loaded_without_its_payment_cannot_be_cancelled()
    {
        // What EF Core builds without Include(o => o.Payment): cancelling it would forget the refund.
        var order = PlacePaid();
        typeof(Order).GetProperty(nameof(Order.Payment))!.SetValue(order, null);

        Assert.Throws<InvalidOperationException>(order.Cancel);

        Assert.Equal(OrderStatus.Placed, order.Status);
        Assert.Equal(3, _icon.Stock.Value);
    }

    [Fact]
    public void An_order_paid_on_delivery_knows_no_online_payment()
    {
        var order = PlaceOnDelivery();

        Assert.Throws<InvalidOperationException>(() => Confirm(order));
        Assert.Throws<InvalidOperationException>(order.ExpirePayment);
    }
}
