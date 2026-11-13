using eShopMonolith.Application.Requests.Order;
using eShopMonolith.Application.Responses.Order;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>
/// Customers together with their Identity account (e-mail, lock-out). Implemented in Infrastructure, because it needs
/// the Identity tables – but it is one query over one database, not a merge of modules.
/// </summary>
public interface ICustomerDirectory
{
    Task<PagedResult<CustomerSummaryResponse>> GetPagedAsync(CustomerListRequest request, CancellationToken cancellationToken = default);

    Task<CustomerSummaryResponse?> GetAsync(string userId, CancellationToken cancellationToken = default);

    Task<int> CountAsync(CancellationToken cancellationToken = default);

    /// <summary>The e-mail address and display name of a customer (by the <c>Customer</c> id), or <c>null</c>.</summary>
    Task<CustomerContact?> GetContactAsync(Guid customerId, CancellationToken cancellationToken = default);

    /// <summary>Whether the user confirmed the e-mail address (needed before the first order). <c>false</c> for an unknown user.</summary>
    Task<bool> IsEmailConfirmedAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>Blocks (cannot log in, current sessions end) or unblocks a customer. Never an admin.</summary>
    Task<Result> SetBlockedAsync(string userId, bool blocked, CancellationToken cancellationToken = default);
}
