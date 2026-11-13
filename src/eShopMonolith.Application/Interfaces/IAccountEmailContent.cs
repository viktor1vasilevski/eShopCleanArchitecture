using eShopMonolith.Application.Messaging;
using eShopMonolith.Application.Responses.Account;

namespace eShopMonolith.Application.Interfaces;

/// <summary>
/// The address and a fresh token for an account e-mail, asked for when the e-mail is sent. Implemented in
/// Infrastructure, because tokens come from ASP.NET Core Identity.
/// </summary>
public interface IAccountEmailContent
{
    /// <summary>
    /// <c>null</c> when the e-mail is no longer needed: the user is gone, is not a customer, is blocked, or – for
    /// <see cref="AccountEmailKind.ConfirmEmail"/> – has confirmed the address meanwhile.
    /// </summary>
    Task<AccountEmailDetails?> GetAsync(AccountEmailKind kind, string userId, CancellationToken cancellationToken = default);
}
