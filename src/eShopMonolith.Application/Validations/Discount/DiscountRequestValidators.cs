using eShopMonolith.Application.Requests.Discount;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Domain.ValueObjects;
using FluentValidation;
using DiscountEntity = eShopMonolith.Domain.Entities.Discount;

namespace eShopMonolith.Application.Validations.Discount;

public sealed class CreateDiscountRequestValidator : AbstractValidator<CreateDiscountRequest>
{
    public CreateDiscountRequestValidator() => this.AddDiscountRules();
}

public sealed class UpdateDiscountRequestValidator : AbstractValidator<UpdateDiscountRequest>
{
    public UpdateDiscountRequestValidator()
    {
        this.AddDiscountRules();
        RuleFor(x => x.ConcurrencyToken).NotEmpty();
    }
}

/// <summary>Rules shared by the create and update validators. Limits come from the domain, which checks them again.</summary>
internal static class DiscountRuleExtensions
{
    public static void AddDiscountRules<T>(this AbstractValidator<T> validator) where T : IDiscountRequest
    {
        validator.RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Name is required.")
            .MaximumLength(DiscountName.MaxLength);

        validator.RuleFor(x => x.Type).IsInEnum().WithMessage("Choose a percentage or a fixed amount.");

        validator.RuleFor(x => x.Value)
            .Must(v => v >= 1 && v <= DiscountEntity.MaxPercentage && decimal.Truncate(v) == v)
            .When(x => x.Type == DiscountType.Percentage)
            .WithMessage($"The percentage must be a whole number from 1 to {DiscountEntity.MaxPercentage}.");

        validator.RuleFor(x => x.Value)
            .GreaterThan(0).WithMessage("The amount must be greater than zero.")
            .LessThanOrEqualTo(UnitPrice.MaxValue).WithMessage($"The amount cannot be greater than {UnitPrice.MaxValue:N0}.")
            .PrecisionScale(18, UnitPrice.DecimalPlaces, ignoreTrailingZeros: true)
            .WithMessage($"The amount cannot have more than {UnitPrice.DecimalPlaces} decimal places.")
            .When(x => x.Type == DiscountType.FixedAmount);

        validator.RuleFor(x => x.Scope).IsInEnum().WithMessage("Choose whether the discount is for a product or a category.");

        validator.RuleFor(x => x.TargetId)
            .NotEmpty()
            .WithMessage(x => x.Scope == DiscountScope.Category ? "Category is required." : "Product is required.");

        validator.RuleFor(x => x.EndsAtUtc)
            .Must((request, end) => end is null || end > request.StartsAtUtc)
            .WithMessage("The end must be after the start.");
    }
}
