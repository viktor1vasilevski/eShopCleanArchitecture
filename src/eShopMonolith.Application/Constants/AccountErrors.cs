using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Constants;

public static class AccountErrors
{
    // Deliberately generic: do not reveal whether the email exists.
    public static readonly Error InvalidCredentials = new("Account.InvalidCredentials", "Invalid email or password.");
    public static readonly Error LockedOut = new("Account.LockedOut", "This account is temporarily locked. Try again later.");
    public static readonly Error NotAllowed = new("Account.NotAllowed", "This account is not allowed to sign in.");

    public static readonly Error UserNotFound = new("Account.UserNotFound", "The current user could not be found.");
    public static readonly Error IncorrectCurrentPassword = new("Account.IncorrectCurrentPassword", "The current password is incorrect.");

    /// <summary>The new password was rejected by the password policy; the message lists the reasons.</summary>
    public static Error PasswordRejected(IEnumerable<string> reasons) =>
        new("Account.PasswordRejected", string.Join(" ", reasons));
}
