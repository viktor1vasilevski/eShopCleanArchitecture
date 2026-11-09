using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Constants;

public static class AccountErrors
{
    // Deliberately generic: do not reveal whether the email exists.
    public static readonly Error InvalidCredentials = new("Account.InvalidCredentials", "Invalid email or password.");
    public static readonly Error LockedOut = new("Account.LockedOut", "This account is temporarily locked. Try again later.");
    public static readonly Error NotAllowed = new("Account.NotAllowed", "This account is not allowed to sign in.");
}
