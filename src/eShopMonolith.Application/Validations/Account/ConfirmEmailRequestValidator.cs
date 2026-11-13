using eShopMonolith.Application.Requests.Account;
using FluentValidation;

namespace eShopMonolith.Application.Validations.Account;

public sealed class ConfirmEmailRequestValidator : AbstractValidator<ConfirmEmailRequest>
{
    public ConfirmEmailRequestValidator()
    {
        RuleFor(x => x.UserId).ValidLinkUserId();
        RuleFor(x => x.Token).ValidLinkToken();
    }
}
