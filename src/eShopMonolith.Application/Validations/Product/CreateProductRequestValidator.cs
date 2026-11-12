using eShopMonolith.Application.Requests.Product;
using FluentValidation;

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
