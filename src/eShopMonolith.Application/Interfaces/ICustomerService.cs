using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Interfaces;

/// <summary>The customer's own data that is not about signing in.</summary>
public interface ICustomerService
{
    /// <summary>
    /// Changes the display name. Stored once on <see cref="Customer"/>, so every review shows the new name at once –
    /// eShopAzure had to update a copy on every review.
    /// </summary>
    Task<Result> ChangeDisplayNameAsync(string userId, ChangeDisplayNameRequest request, CancellationToken cancellationToken = default);
}
