using eShopMonolith.Application.Requests.Discount;
using eShopMonolith.Application.Responses.Discount;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Services;

namespace eShopMonolith.Application.Interfaces;

/// <summary>A product to price: which product, its category (for category discounts) and its catalog price.</summary>
public sealed record ProductPriceInput(Guid ProductId, Guid CategoryId, decimal ListPrice);

/// <summary>
/// Applies the discounts that are active right now to catalog prices. Every place that shows or charges a price goes
/// through this, so the shop, the basket and the order always agree.
/// </summary>
public interface IProductPricing
{
    /// <summary>Prices all given products with one database query. The result has an entry for every input.</summary>
    Task<IReadOnlyDictionary<Guid, PriceQuote>> QuoteAsync(IReadOnlyCollection<ProductPriceInput> products, CancellationToken cancellationToken = default);
}

/// <summary>The generic repository for discounts plus the row version for the edit form (same pattern as products).</summary>
public interface IDiscountRepository : IRepository<Discount>
{
    /// <summary>The discount for the edit form with its status at <paramref name="utcNow"/> and its concurrency token.</summary>
    Task<DiscountResponse?> GetForEditAsync(Guid id, DateTime utcNow, CancellationToken cancellationToken = default);

    /// <summary>Returns <c>false</c> if <paramref name="concurrencyToken"/> is not a valid token.</summary>
    bool TrySetConcurrencyToken(Discount discount, string concurrencyToken);
}

/// <summary>Discount management for the admin. Requests are expected to be validated by the caller (FluentValidation).</summary>
public interface IDiscountAdminService
{
    Task<PagedResult<DiscountListItemResponse>> GetPagedAsync(DiscountListRequest request, CancellationToken cancellationToken = default);

    Task<Result<DiscountResponse>> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Creates an enabled discount and returns its id. Fails if the product or category does not exist.</summary>
    Task<Result<Guid>> CreateAsync(CreateDiscountRequest request, CancellationToken cancellationToken = default);

    /// <summary>Updates a discount. Fails with a concurrency conflict if it was changed since it was loaded.</summary>
    Task<Result> UpdateAsync(Guid id, UpdateDiscountRequest request, CancellationToken cancellationToken = default);

    /// <summary>Switches the discount on or off without touching its dates.</summary>
    Task<Result> SetEnabledAsync(Guid id, bool isEnabled, CancellationToken cancellationToken = default);

    /// <summary>Deletes the discount. Orders placed with it keep their own copy.</summary>
    Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
