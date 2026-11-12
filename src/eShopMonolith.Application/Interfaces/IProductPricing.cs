using eShopMonolith.Application.Requests.Discount;
using eShopMonolith.Domain.Services;

namespace eShopMonolith.Application.Interfaces;

/// <summary>
/// Applies the discounts that are active right now to catalog prices. Every place that shows or charges a price goes
/// through this, so the shop, the basket and the order always agree.
/// </summary>
public interface IProductPricing
{
    /// <summary>Prices all given products with one database query. The result has an entry for every input.</summary>
    Task<IReadOnlyDictionary<Guid, PriceQuote>> QuoteAsync(IReadOnlyCollection<ProductPriceInput> products, CancellationToken cancellationToken = default);
}
