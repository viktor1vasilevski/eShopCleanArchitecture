using eShopMonolith.Application.Requests.Order;
using eShopMonolith.Application.Responses.Order;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>The admin's view of customers: account, orders and reviews.</summary>
public interface ICustomerAdminService
{
    Task<PagedResult<CustomerSummaryResponse>> GetPagedAsync(CustomerListRequest request, CancellationToken cancellationToken = default);

    Task<Result<CustomerDetailsResponse>> GetAsync(string userId, CancellationToken cancellationToken = default);

    Task<Result> BlockAsync(string userId, CancellationToken cancellationToken = default);

    Task<Result> UnblockAsync(string userId, CancellationToken cancellationToken = default);

    Task<int> CountAsync(CancellationToken cancellationToken = default);
}
