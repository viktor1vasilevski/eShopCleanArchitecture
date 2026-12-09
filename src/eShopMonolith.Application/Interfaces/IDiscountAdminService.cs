using eShopMonolith.Application.Requests.Discount;
using eShopMonolith.Application.Responses.Discount;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>Requests are validated by the caller (FluentValidation).</summary>
public interface IDiscountAdminService
{
    Task<PagedResult<DiscountListItemResponse>> GetPagedAsync(DiscountListRequest request, CancellationToken cancellationToken = default);

    Task<Result<DiscountResponse>> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Enabled. Fails if the product or category does not exist.</summary>
    Task<Result<Guid>> CreateAsync(CreateDiscountRequest request, CancellationToken cancellationToken = default);

    /// <summary>A concurrency conflict if it was changed since it was loaded.</summary>
    Task<Result> UpdateAsync(Guid id, UpdateDiscountRequest request, CancellationToken cancellationToken = default);

    /// <summary>Without touching its dates.</summary>
    Task<Result> SetEnabledAsync(Guid id, bool isEnabled, CancellationToken cancellationToken = default);

    /// <summary>Orders placed with it keep their own copy.</summary>
    Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
