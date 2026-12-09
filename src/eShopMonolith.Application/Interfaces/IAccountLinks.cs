namespace eShopMonolith.Application.Interfaces;

/// <summary>
/// Absolute links for e-mails, from the shop's public address: the background sender has no request to take the host
/// from.
/// </summary>
public interface IAccountLinks
{
    Uri ConfirmEmail(string userId, string token);

    Uri ResetPassword(string userId, string token);
}
