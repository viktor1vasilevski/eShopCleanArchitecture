using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Discount;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Services;

namespace eShopMonolith.Application.Services;

internal sealed class ProductPricing(IRepository<Discount> discounts, TimeProvider timeProvider) : IProductPricing
{
    public async Task<IReadOnlyDictionary<Guid, PriceQuote>> QuoteAsync(
        IReadOnlyCollection<ProductPriceInput> products, CancellationToken cancellationToken = default)
    {
        if (products.Count == 0)
            return new Dictionary<Guid, PriceQuote>();

        // "Now" from TimeProvider, so tests can move the clock (scheduled -> active -> expired).
        var utcNow = timeProvider.GetUtcNow().UtcDateTime;
        var productIds = products.Select(p => p.ProductId).Distinct().ToList();
        var categoryIds = products.Select(p => p.CategoryId).Distinct().ToList();

        // One query for the whole page: the discounts active now for any of these products or their categories.
        var active = await discounts.GetAsync(
            d => d,
            filter: d => d.IsEnabled && d.StartsAtUtc <= utcNow && (d.EndsAtUtc == null || d.EndsAtUtc > utcNow)
                && ((d.ProductId != null && productIds.Contains(d.ProductId.Value))
                    || (d.CategoryId != null && categoryIds.Contains(d.CategoryId.Value))),
            cancellationToken: cancellationToken);

        return products
            .DistinctBy(p => p.ProductId)
            .ToDictionary(
                p => p.ProductId,
                p => PriceCalculator.Quote(p.ListPrice, p.ProductId, p.CategoryId, active, utcNow));
    }
}
