using eShopMonolith.Application.Settings;

namespace eShopMonolith.Infrastructure.Options;

/// <summary>Bound from <c>Payments</c>: rules for every provider.</summary>
public sealed class PaymentOptions
{
    public const string SectionName = "Payments";

    /// <summary>How long an unpaid order keeps its stock.</summary>
    public TimeSpan HoldTime { get; set; } = PaymentSettings.DefaultHoldTime;
}
