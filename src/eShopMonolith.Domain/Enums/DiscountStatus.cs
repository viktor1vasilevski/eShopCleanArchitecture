namespace eShopMonolith.Domain.Enums;

/// <summary>
/// Where a discount is in its life at a given moment. Computed from the dates and the enabled flag, never stored,
/// so it can never be out of date. No member uses 0.
/// </summary>
public enum DiscountStatus
{
    /// <summary>Enabled, but the start date has not come yet.</summary>
    Scheduled = 1,

    /// <summary>Enabled and inside its date range: prices are lowered now.</summary>
    Active = 2,

    /// <summary>The end date has passed.</summary>
    Expired = 3,

    /// <summary>Switched off by the admin (wins over the dates).</summary>
    Disabled = 4,
}
