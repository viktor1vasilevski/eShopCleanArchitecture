using eShopMonolith.Application.Requests.Discount;
using FluentValidation;

namespace eShopMonolith.Application.Validations.Discount;

public sealed class UpdateDiscountRequestValidator : AbstractValidator<UpdateDiscountRequest>
{
    public UpdateDiscountRequestValidator()
    {
        this.AddDiscountRules();
        RuleFor(x => x.ConcurrencyToken).NotEmpty();
    }
}
