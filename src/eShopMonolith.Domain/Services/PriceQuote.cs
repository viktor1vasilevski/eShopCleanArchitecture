namespace eShopMonolith.Domain.Services;

/// <summary>The price of one unit right now: the catalog (list) price and what the customer pays after the best discount.</summary>
/// <param name="DiscountName"><c>null</c> when no discount applies.</param>
/// <param name="DiscountLabel">Badge text such as "-20%"; <c>null</c> when no discount applies.</param>
/// <param name="DiscountEndsAtUtc">When the applied discount ends; <c>null</c> without a discount or without an end date.</param>
public sealed record PriceQuote(
    decimal ListPrice,
    decimal FinalPrice,
    string? DiscountName = null,
    string? DiscountLabel = null,
    DateTime? DiscountEndsAtUtc = null)
{
    public bool HasDiscount => FinalPrice < ListPrice;

    /// <summary>How much one unit is cheaper than the list price.</summary>
    public decimal Savings => ListPrice - FinalPrice;

    /// <summary>A price without a discount.</summary>
    public static PriceQuote Regular(decimal listPrice) => new(listPrice, listPrice);
}
