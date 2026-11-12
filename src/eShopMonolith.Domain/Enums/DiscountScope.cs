namespace eShopMonolith.Domain.Enums;

/// <summary>Which products a discount applies to. No member uses 0.</summary>
public enum DiscountScope
{
    /// <summary>One product.</summary>
    Product = 1,

    /// <summary>Every product of one category, also products added to it later.</summary>
    Category = 2,
}
