using FluentValidation;

namespace eShopMonolith.Application.Validations.Account;

/// <summary>Rules for the values that come from an e-mail link (user id, token).</summary>
internal static class AccountLinkRuleExtensions
{
    public const int UserIdMaxLength = 450; // AspNetUsers.Id

    /// <summary>Identity's tokens are a few hundred characters; anything far longer is not one.</summary>
    public const int TokenMaxLength = 2000;

    /// <summary>One message for every broken link: the user can only open it again or ask for a new one.</summary>
    public const string BrokenLinkMessage = "This link is incomplete. Open the link from the e-mail again.";

    public static IRuleBuilderOptions<T, string> ValidLinkUserId<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().WithMessage(BrokenLinkMessage).MaximumLength(UserIdMaxLength).WithMessage(BrokenLinkMessage);

    public static IRuleBuilderOptions<T, string> ValidLinkToken<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().WithMessage(BrokenLinkMessage).MaximumLength(TokenMaxLength).WithMessage(BrokenLinkMessage);
}
