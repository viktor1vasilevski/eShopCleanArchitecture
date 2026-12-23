namespace eShopMonolith.Application.Settings;

/// <param name="HoldTime">How long an unpaid order keeps its stock.</param>
public sealed record PaymentSettings(TimeSpan HoldTime)
{
    /// <summary>Enough for a customer, short for the stock, and within the time a provider keeps a purchase open.</summary>
    public static readonly TimeSpan DefaultHoldTime = TimeSpan.FromHours(1);
}
