using eShopMonolith.Application.Messaging;
using eShopMonolith.Application.Responses.Account;

namespace eShopMonolith.Application.Interfaces;

/// <summary>The address and a fresh token, asked for when the e-mail is sent.</summary>
public interface IAccountEmailContent
{
    /// <summary>
    /// <c>null</c> when no longer needed: the user is gone, not a customer, blocked, or confirmed the address meanwhile.
    /// </summary>
    Task<AccountEmailDetails?> GetAsync(AccountEmailKind kind, string userId, CancellationToken cancellationToken = default);
}
