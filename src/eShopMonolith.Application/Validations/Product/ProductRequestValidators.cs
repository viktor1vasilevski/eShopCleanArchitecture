using eShopMonolith.Application.Requests.Product;
using eShopMonolith.Domain.ValueObjects;
using FluentValidation;
using ProductEntity = eShopMonolith.Domain.Entities.Product;

namespace eShopMonolith.Application.Validations.Product;

public sealed class CreateProductRequestValidator : AbstractValidator<CreateProductRequest>
{
    public CreateProductRequestValidator()
    {
        RuleFor(x => x.Name).ProductName();
        RuleFor(x => x.Description).ProductDescription();
        RuleFor(x => x.Price).ProductPrice();
        RuleFor(x => x.Stock).ProductStock();
        RuleFor(x => x.CategoryId).ProductCategory();
    }
}

public sealed class UpdateProductRequestValidator : AbstractValidator<UpdateProductRequest>
{
    public UpdateProductRequestValidator()
    {
        RuleFor(x => x.Name).ProductName();
        RuleFor(x => x.Description).ProductDescription();
        RuleFor(x => x.Price).ProductPrice();
        RuleFor(x => x.Stock).ProductStock();
        RuleFor(x => x.CategoryId).ProductCategory();
        RuleFor(x => x.ConcurrencyToken).NotEmpty();
    }
}

/// <summary>Rules shared by the create and update product validators. Limits come from the domain.</summary>
internal static class ProductRuleExtensions
{
    public static IRuleBuilderOptions<T, string> ProductName<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().WithMessage("Name is required.")
            .MaximumLength(Domain.ValueObjects.ProductName.MaxLength);

    public static IRuleBuilderOptions<T, string?> ProductDescription<T>(this IRuleBuilder<T, string?> rule) =>
        rule.MaximumLength(ProductEntity.DescriptionMaxLength);

    public static IRuleBuilderOptions<T, decimal> ProductPrice<T>(this IRuleBuilder<T, decimal> rule) =>
        rule.GreaterThan(0).WithMessage("Price must be greater than zero.")
            .LessThanOrEqualTo(UnitPrice.MaxValue).WithMessage($"Price cannot be greater than {UnitPrice.MaxValue:N0}.")
            .PrecisionScale(18, UnitPrice.DecimalPlaces, ignoreTrailingZeros: true)
            .WithMessage($"Price cannot have more than {UnitPrice.DecimalPlaces} decimal places.");

    public static IRuleBuilderOptions<T, int> ProductStock<T>(this IRuleBuilder<T, int> rule) =>
        rule.GreaterThanOrEqualTo(0).WithMessage("Stock cannot be negative.");

    public static IRuleBuilderOptions<T, Guid> ProductCategory<T>(this IRuleBuilder<T, Guid> rule) =>
        rule.NotEmpty().WithMessage("Category is required.");
}
