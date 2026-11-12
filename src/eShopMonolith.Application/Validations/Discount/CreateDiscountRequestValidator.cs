using eShopMonolith.Application.Requests.Discount;
using FluentValidation;

namespace eShopMonolith.Application.Validations.Discount;

public sealed class CreateDiscountRequestValidator : AbstractValidator<CreateDiscountRequest>
{
    public CreateDiscountRequestValidator() => this.AddDiscountRules();
}
