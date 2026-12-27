namespace eShopMonolith.Application.Diagnostics;

/// <summary>Values of the <c>outcome</c> tag of <c>shop.payments</c> (<see cref="ShopMetrics"/>).</summary>
public static class PaymentOutcomes
{
    public const string Completed = "completed";
    /// <summary>One card, not the payment: another card may follow.</summary>
    public const string Declined = "declined";
    public const string Expired = "expired";
    public const string Refunded = "refunded";
    public const string RefundFailed = "refund_failed";
}
