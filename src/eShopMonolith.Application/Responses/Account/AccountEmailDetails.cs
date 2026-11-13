namespace eShopMonolith.Application.Responses.Account;

/// <summary>
/// What an account e-mail needs at the moment it is sent: the address, the name and a fresh token with its lifespan.
/// Personal data and a secret: <see cref="ToString"/> leaves all of them out.
/// </summary>
public sealed record AccountEmailDetails(string Email, string DisplayName, string Token, TimeSpan ValidFor)
{
    public override string ToString() => "AccountEmailDetails";
}
