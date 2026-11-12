using eShopMonolith.Application.Requests.Product;
using FluentValidation;

namespace eShopMonolith.Application.Validations.Product;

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
