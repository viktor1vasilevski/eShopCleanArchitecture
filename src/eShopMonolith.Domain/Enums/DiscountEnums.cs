namespace eShopMonolith.Domain.Enums;

/// <summary>How a discount lowers the price. No member uses 0, so an unset value is never mistaken for a real one.</summary>
public enum DiscountType
{
    /// <summary>A whole-number percentage of the price, e.g. 20 (%).</summary>
    Percentage = 1,

    /// <summary>A fixed amount off each unit, e.g. 200.</summary>
    FixedAmount = 2,
}

/// <summary>Which products a discount applies to. No member uses 0.</summary>
public enum DiscountScope
{
    /// <summary>One product.</summary>
    Product = 1,

    /// <summary>Every product of one category, also products added to it later.</summary>
    Category = 2,
}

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
