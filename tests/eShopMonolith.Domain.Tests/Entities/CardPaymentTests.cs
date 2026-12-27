using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Domain.Services;
using eShopMonolith.Domain.ValueObjects;

namespace eShopMonolith.Domain.Tests.Entities;

/// <summary>A payment by card: the customer stays in the shop, and may try another card when the bank says no.</summary>
public sealed class CardPaymentTests
{
    private static readonly DateTime Now = new(2026, 12, 27, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Category Icons = Category.Create("Icons", null);
    private static readonly Customer Ana = Customer.Create("user-1", "Ana");

    private readonly Product _icon = Product.Create("Icon", null, 30m, 5, Icons);

    private Order Place(PaymentChannel channel = PaymentChannel.Card) => Order.PlaceForOnlinePayment(
        "2026-001000", Ana, DeliveryAddress.Create("Ana", "Main 1", "Skopje", "1000", "North Macedonia", "+389 70 000 000"),
        [(_icon, 1, PriceQuote.Regular(_icon.Price.Value))], "Bank", channel);

    /// <summary>One card after the other, each with a purchase of its own: ORDER-1, ORDER-2, …</summary>
    private static void Decline(Payment payment, int cards)
    {
        for (var i = 0; i < cards; i++)
        {
            var reference = $"ORDER-{payment.DeclinedCards + 1}";
            payment.RecordStart(reference, null);
            Assert.True(payment.RecordDecline(reference));
        }
    }

    private static void AssertRefused(string code, Action action) =>
        Assert.Equal(code, Assert.Throws<DomainException>(action).Code);

    [Theory]
    [InlineData(PaymentChannel.Card)]
    [InlineData(PaymentChannel.ProviderPage)]
    public void The_payment_remembers_how_the_customer_chose_to_pay(PaymentChannel channel)
    {
        var payment = Place(channel).Payment!;

        Assert.Equal((channel, 0), (payment.Channel, payment.DeclinedCards));
    }

    [Fact]
    public void A_card_payment_starts_without_a_page_to_go_to()
    {
        var payment = Place().Payment!;

        payment.RecordStart("ORDER-1", null);

        Assert.Equal("ORDER-1", payment.ProviderReference);
        Assert.Null(payment.ApprovalUrl);
    }

    [Fact]
    public void A_link_belongs_to_the_provider_s_page_and_only_to_it()
    {
        Assert.ThrowsAny<ArgumentException>(() => Place().Payment!.RecordStart("ORDER-1", "https://bank.test/pay/1"));
        Assert.ThrowsAny<ArgumentException>(() => Place(PaymentChannel.ProviderPage).Payment!.RecordStart("ORDER-1", null));
    }

    [Fact]
    public void A_purchase_that_may_still_be_paid_is_not_replaced()
    {
        var payment = Place().Payment!;
        payment.RecordStart("ORDER-1", null);

        AssertRefused(DomainErrorCodes.PaymentInvalidTransition, () => payment.RecordStart("ORDER-2", null));

        Assert.Equal("ORDER-1", payment.ProviderReference);
    }

    [Fact]
    public void After_a_declined_card_another_one_can_pay_the_order()
    {
        var order = Place();
        var payment = order.Payment!;
        payment.RecordStart("ORDER-1", null);

        Assert.True(payment.RecordDecline("ORDER-1"));

        Assert.Equal((PaymentStatus.Started, OrderStatus.AwaitingPayment, 1), (payment.Status, order.Status, payment.DeclinedCards));
        // Nobody asks for the money of a dead purchase again.
        Assert.Null(payment.ProviderReference);

        payment.RecordStart("ORDER-2", null);
        Assert.True(order.ConfirmPayment("CAPTURE-2", 30m, "USD", Now));
        Assert.Equal(OrderStatus.Placed, order.Status);
    }

    [Fact]
    public void The_same_declined_card_counts_once()
    {
        var payment = Place().Payment!;
        payment.RecordStart("ORDER-1", null);
        payment.RecordDecline("ORDER-1");
        payment.RecordStart("ORDER-2", null);

        // A second tab, late, must not end the purchase the customer is paying now.
        Assert.False(payment.RecordDecline("ORDER-1"));

        Assert.Equal(("ORDER-2", 1), (payment.ProviderReference, payment.DeclinedCards));
    }

    [Fact]
    public void A_payment_that_is_over_has_no_declined_card()
    {
        var paid = Place();
        paid.Payment!.RecordStart("ORDER-1", null);
        paid.ConfirmPayment("CAPTURE-1", 30m, "USD", Now);
        var expired = Place();
        expired.Payment!.RecordStart("ORDER-2", null);
        expired.ExpirePayment();

        Assert.False(paid.Payment.RecordDecline("ORDER-1"));
        Assert.False(expired.Payment.RecordDecline("ORDER-2"));

        Assert.Equal((PaymentStatus.Completed, "ORDER-1", 0), (paid.Payment.Status, paid.Payment.ProviderReference, paid.Payment.DeclinedCards));
        Assert.Equal((PaymentStatus.Expired, "ORDER-2", 0), (expired.Payment.Status, expired.Payment.ProviderReference, expired.Payment.DeclinedCards));
    }

    [Fact]
    public void The_last_allowed_card_can_still_pay()
    {
        var order = Place();
        Decline(order.Payment!, Payment.MaxDeclinedCards - 1);

        Assert.True(order.Payment!.AcceptsAnotherCard);
        order.Payment.RecordStart("LAST", null);

        Assert.True(order.ConfirmPayment("CAPTURE-1", 30m, "USD", Now));
    }

    [Fact]
    public void After_too_many_declined_cards_the_order_takes_no_more()
    {
        var order = Place();
        var payment = order.Payment!;
        Decline(payment, Payment.MaxDeclinedCards);

        Assert.False(payment.AcceptsAnotherCard);
        AssertRefused(DomainErrorCodes.PaymentTooManyDeclinedCards, () => payment.RecordStart("ONE-MORE", null));

        Assert.Null(payment.ProviderReference);
        // It ends like every order nobody paid.
        order.ExpirePayment();
        Assert.Equal((OrderStatus.Cancelled, 5), (order.Status, _icon.Stock.Value));
    }

    [Fact]
    public void On_the_provider_s_page_the_provider_asks_for_another_card_itself()
    {
        var payment = Place(PaymentChannel.ProviderPage).Payment!;
        payment.RecordStart("ORDER-1", "https://bank.test/pay/1");

        Assert.Throws<InvalidOperationException>(() => payment.RecordDecline("ORDER-1"));

        Assert.Equal("ORDER-1", payment.ProviderReference);
    }
}
