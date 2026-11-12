using eShopMonolith.Application.Requests.Account;
using FluentValidation;

namespace eShopMonolith.Application.Validations.Account;

public sealed class ChangeDisplayNameRequestValidator : AbstractValidator<ChangeDisplayNameRequest>
{
    public ChangeDisplayNameRequestValidator()
    {
        RuleFor(x => x.DisplayName).ValidDisplayName();
    }
}
