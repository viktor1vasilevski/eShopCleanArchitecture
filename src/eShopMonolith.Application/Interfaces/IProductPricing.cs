using eShopMonolith.Application.Requests.Discount;
using eShopMonolith.Domain.Services;

namespace eShopMonolith.Application.Interfaces;

/// <summary>Every place that shows or charges a price goes through this, so shop, basket and order always agree.</summary>
public interface IProductPricing
{
    /// <summary>One database query; an entry for every input.</summary>
    Task<IReadOnlyDictionary<Guid, PriceQuote>> QuoteAsync(IReadOnlyCollection<ProductPriceInput> products, CancellationToken cancellationToken = default);
}
