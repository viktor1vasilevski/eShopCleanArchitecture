using eShopMonolith.Application.Requests.Order;
using eShopMonolith.Application.Responses.Order;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>Customers with their Identity account (e-mail, lockout): one query over both tables.</summary>
public interface ICustomerDirectory
{
    Task<PagedResult<CustomerSummaryResponse>> GetPagedAsync(CustomerListRequest request, CancellationToken cancellationToken = default);

    Task<CustomerSummaryResponse?> GetAsync(string userId, CancellationToken cancellationToken = default);

    Task<int> CountAsync(CancellationToken cancellationToken = default);

    Task<CustomerContact?> GetContactAsync(Guid customerId, CancellationToken cancellationToken = default);

    /// <summary>Needed before the first order. <c>false</c> for an unknown user.</summary>
    Task<bool> IsEmailConfirmedAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>Blocked: cannot sign in, current sessions end. Never an admin.</summary>
    Task<Result> SetBlockedAsync(string userId, bool blocked, CancellationToken cancellationToken = default);
}
