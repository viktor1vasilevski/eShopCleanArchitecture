namespace eShopMonolith.Application.Interfaces;

/// <summary>
/// Absolute links to the shop's account pages, for e-mails. Implemented in Web, which knows the routes and the shop's
/// public address – the background sender has no HTTP request to take the host from.
/// </summary>
public interface IAccountLinks
{
    Uri ConfirmEmail(string userId, string token);

    Uri ResetPassword(string userId, string token);
}
