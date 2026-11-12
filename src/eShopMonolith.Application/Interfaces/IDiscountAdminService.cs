using eShopMonolith.Application.Requests.Discount;
using eShopMonolith.Application.Responses.Discount;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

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
