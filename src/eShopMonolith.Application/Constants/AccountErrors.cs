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

    // Registration and account management.
    public static readonly Error EmailTaken = new("Account.EmailTaken", "An account with this email already exists.");
    public static readonly Error IncorrectPassword = new("Account.IncorrectPassword", "The password is incorrect.");
    public static readonly Error NotACustomer = new("Account.NotACustomer", "Only customer accounts can be changed or deleted here.");

    // Two-factor sign-in.
    public static readonly Error InvalidTwoFactorCode = new(
        "Account.InvalidTwoFactorCode", "The code is not valid. Check that the time on your phone is right and try again.");
    public static readonly Error TwoFactorSignInExpired = new(
        "Account.TwoFactorSignInExpired", "Your sign-in took too long. Log in with your password again.");
    public static readonly Error TwoFactorNotEnabled = new(
        "Account.TwoFactorNotEnabled", "Two-factor sign-in is not set up for this account.");

    /// <summary>"Connected apps" (Phase 22): no connection with this id belongs to the user.</summary>
    public static readonly Error ConnectionNotFound = new(
        "Account.ConnectionNotFound", "This connected app does not exist (any more).");

    // E-mail links. One error for unknown user, wrong, used or expired token: the page must not tell which.
    public static readonly Error InvalidToken = new(
        "Account.InvalidToken", "This link is not valid any more. It may have expired or been used already – ask for a new one.");

    /// <summary>Identity rejected the new account; the message lists the reasons.</summary>
    public static Error RegistrationRejected(IEnumerable<string> reasons) =>
        new("Account.RegistrationRejected", string.Join(" ", reasons));

    /// <summary>The new password was rejected by the password policy; the message lists the reasons.</summary>
    public static Error PasswordRejected(IEnumerable<string> reasons) =>
        new("Account.PasswordRejected", string.Join(" ", reasons));
}
