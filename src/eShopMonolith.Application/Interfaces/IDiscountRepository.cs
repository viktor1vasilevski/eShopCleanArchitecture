using eShopMonolith.Application.Responses.Discount;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Interfaces;

/// <summary>The generic repository for discounts plus the row version for the edit form (same pattern as products).</summary>
public interface IDiscountRepository : IRepository<Discount>
{
    /// <summary>The discount for the edit form with its status at <paramref name="utcNow"/> and its concurrency token.</summary>
    Task<DiscountResponse?> GetForEditAsync(Guid id, DateTime utcNow, CancellationToken cancellationToken = default);

    /// <summary>Returns <c>false</c> if <paramref name="concurrencyToken"/> is not a valid token.</summary>
    bool TrySetConcurrencyToken(Discount discount, string concurrencyToken);
}
