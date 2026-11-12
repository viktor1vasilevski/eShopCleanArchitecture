using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Domain.Primitives;

namespace eShopMonolith.Domain.Services;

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
            .ThenBy(c => c.Discount.Id, SequentialGuid.CreationOrder) // the oldest first (same order as in SQL)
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
