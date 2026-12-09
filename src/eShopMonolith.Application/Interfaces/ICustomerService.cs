using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Interfaces;

public interface ICustomerService
{
    /// <summary>Stored once on <see cref="Customer"/>, so every review shows the new name at once.</summary>
    Task<Result> ChangeDisplayNameAsync(string userId, ChangeDisplayNameRequest request, CancellationToken cancellationToken = default);
}
