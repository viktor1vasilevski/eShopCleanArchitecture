using eShopMonolith.Application.Requests.Product;
using FluentValidation;

namespace eShopMonolith.Application.Validations.Product;

public sealed class AddStockRequestValidator : AbstractValidator<AddStockRequest>
{
    public AddStockRequestValidator() =>
        RuleFor(x => x.Quantity).InclusiveBetween(1, AddStockRequest.MaxQuantity)
            .WithMessage($"Enter a number between 1 and {AddStockRequest.MaxQuantity:N0}.");
}
