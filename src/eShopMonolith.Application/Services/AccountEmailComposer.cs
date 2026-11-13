using System.Globalization;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Messaging;

namespace eShopMonolith.Application.Services;

/// <summary>
/// The text of an account e-mail, built <b>when it is sent</b>: the token is made now and lives only in the e-mail
/// (see <see cref="AccountEmailMessage"/>). Plain text, English, like the order e-mails.
/// </summary>
internal sealed class AccountEmailComposer(IAccountEmailContent content, IAccountLinks links)
{
    public const string ConfirmEmailSubject = "Confirm your e-mail address";
    public const string ResetPasswordSubject = "Reset your password";

    private const string ShopName = "eShopMonolith";

    /// <summary><c>null</c>: the e-mail is not needed any more (see <see cref="IAccountEmailContent.GetAsync"/>).</summary>
    public async Task<EmailMessage?> ComposeAsync(AccountEmailMessage message, CancellationToken cancellationToken)
    {
        var details = await content.GetAsync(message.Kind, message.UserId, cancellationToken);
        if (details is null)
            return null;

        var greeting = string.IsNullOrWhiteSpace(details.DisplayName) ? "Hello," : $"Hello {details.DisplayName},";
        var validFor = Describe(details.ValidFor);

        var (subject, text) = message.Kind switch
        {
            AccountEmailKind.ConfirmEmail => (
                ConfirmEmailSubject,
                "Please confirm that this is your e-mail address by opening this link:\n\n" +
                $"{links.ConfirmEmail(message.UserId, details.Token)}\n\n" +
                $"You need a confirmed address to place an order. The link is valid for {validFor}.\n" +
                "If you did not create an account, ignore this e-mail."),
            AccountEmailKind.ResetPassword => (
                ResetPasswordSubject,
                "Somebody – hopefully you – asked to reset the password of your account. Choose a new password here:\n\n" +
                $"{links.ResetPassword(message.UserId, details.Token)}\n\n" +
                $"The link is valid for {validFor} and works once.\n" +
                "If it was not you, ignore this e-mail: your password stays as it is."),
            _ => throw new ArgumentOutOfRangeException(nameof(message), message.Kind, "Unknown account e-mail kind."),
        };

        return new EmailMessage(details.Email, subject, $"{greeting}\n\n{text}\n\n{ShopName}");
    }

    /// <summary>"1 hour", "3 days".</summary>
    internal static string Describe(TimeSpan span) => span.TotalDays >= 1
        ? Plural((int)span.TotalDays, "day")
        : Plural(Math.Max(1, (int)span.TotalHours), "hour");

    private static string Plural(int count, string unit) =>
        string.Create(CultureInfo.InvariantCulture, $"{count} {unit}{(count == 1 ? "" : "s")}");
}
