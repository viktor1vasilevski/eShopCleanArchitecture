namespace eShopMonolith.Infrastructure.Payments;

/// <summary>
/// Constants, not settings: no configuration mistake can charge real money. Going live is a change of code, on purpose.
/// </summary>
public static class PayPalSandbox
{
    public static readonly Uri Api = new("https://api-m.sandbox.paypal.com/");

    /// <summary>Where the customer approves a payment.</summary>
    public static readonly Uri Pages = new("https://www.sandbox.paypal.com/");

    /// <summary>PayPal takes the money of an approved order only within this time after it was created.</summary>
    public static readonly TimeSpan CaptureWindow = TimeSpan.FromHours(3);
}
