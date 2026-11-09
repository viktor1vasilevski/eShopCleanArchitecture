using eShopMonolith.Application.Requests.Category;
using eShopMonolith.Domain.ValueObjects;
using FluentValidation;
using CategoryEntity = eShopMonolith.Domain.Entities.Category;

namespace eShopMonolith.Application.Validations.Category;

public sealed class CreateCategoryRequestValidator : AbstractValidator<CreateCategoryRequest>
{
    public CreateCategoryRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Name is required.").MaximumLength(CategoryName.MaxLength);
        RuleFor(x => x.Description).MaximumLength(CategoryEntity.DescriptionMaxLength);
    }
}

public sealed class UpdateCategoryRequestValidator : AbstractValidator<UpdateCategoryRequest>
{
    public UpdateCategoryRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Name is required.").MaximumLength(CategoryName.MaxLength);
        RuleFor(x => x.Description).MaximumLength(CategoryEntity.DescriptionMaxLength);
    }
}
