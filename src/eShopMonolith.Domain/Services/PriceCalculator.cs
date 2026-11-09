using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;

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

/// <summary>
/// Picks the discount for a product. Rule: <b>the best one wins</b> – of all active discounts for the product
/// (its own and its category's), only the one that gives the lowest price is applied; discounts never stack.
/// On a tie the product's own discount wins over the category's (it is the more specific one), then the one created
/// first, so the result never depends on the order the discounts were loaded in.
/// </summary>
public static class PriceCalculator
{
    public static PriceQuote Quote(
        decimal listPrice, Guid productId, Guid categoryId, IEnumerable<Discount> discounts, DateTime utcNow)
    {
        var best = discounts
            .Where(d => d.IsActiveAt(utcNow) && d.AppliesTo(productId, categoryId))
            .Select(d => (Discount: d, Amount: d.AmountOff(listPrice)))
            .Where(c => c.Amount is not null)
            .OrderByDescending(c => c.Amount)
            .ThenBy(c => c.Discount.Scope == DiscountScope.Product ? 0 : 1)
            .ThenBy(c => c.Discount.Id) // Guid v7: time-ordered, so the oldest first
            .FirstOrDefault();

        return best.Discount is null
            ? PriceQuote.Regular(listPrice)
            : new PriceQuote(
                listPrice,
                listPrice - best.Amount!.Value,
                best.Discount.Name.Value,
                best.Discount.Label,
                best.Discount.EndsAtUtc);
    }
}
