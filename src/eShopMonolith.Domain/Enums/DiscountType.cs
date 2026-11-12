namespace eShopMonolith.Domain.Enums;

/// <summary>How a discount lowers the price. No member uses 0, so an unset value is never mistaken for a real one.</summary>
public enum DiscountType
{
    /// <summary>A whole-number percentage of the price, e.g. 20 (%).</summary>
    Percentage = 1,

    /// <summary>A fixed amount off each unit, e.g. 200.</summary>
    FixedAmount = 2,
}
