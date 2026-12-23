using eShopMonolith.Application.Messaging;
using eShopMonolith.Application.Services;

namespace eShopMonolith.Application.Tests.Services;

/// <summary>What a customer reads about money must be true: a paid order asks for nothing at the door.</summary>
public sealed class OrderEmailComposerTests
{
    private static string TextOf(OrderEventType type, bool paid) => OrderEmailComposer.Compose(
        new OrderEventMessage(type, Guid.NewGuid(), "2026-001000", "ana@test.local", "Ana", 60m, DateTime.UtcNow, paid)).Body;

    [Theory]
    [InlineData(OrderEventType.Placed, false, "$60.00 (you pay on delivery)")]
    [InlineData(OrderEventType.Placed, true, "$60.00 (already paid)")]
    [InlineData(OrderEventType.Shipped, false, "have $60.00 ready")]
    [InlineData(OrderEventType.Shipped, true, "nothing to pay on delivery")]
    [InlineData(OrderEventType.Cancelled, false, "Nothing will be charged")]
    [InlineData(OrderEventType.Cancelled, true, "$60.00 is on its way back to you")]
    [InlineData(OrderEventType.PaymentExpired, false, "was not paid in time")]
    [InlineData(OrderEventType.PaymentReturned, true, "$60.00 is on its way back to you")]
    public void The_email_says_what_happens_with_the_money(OrderEventType type, bool paid, string expected) =>
        Assert.Contains(expected, TextOf(type, paid), StringComparison.Ordinal);

    [Fact]
    public void A_message_written_before_online_payments_is_paid_on_delivery()
    {
        const string old = """
            {"type":"Shipped","orderId":"0b5c2f4e-0d1a-4f5b-9c56-1f2a3b4c5d6e","orderNumber":"2026-001000",
             "customerEmail":"ana@test.local","customerName":"Ana","total":60.00,"occurredAtUtc":"2026-12-23T12:00:00Z"}
            """;

        Assert.False(OrderEventMessage.Deserialize(old).Paid);
    }
}
