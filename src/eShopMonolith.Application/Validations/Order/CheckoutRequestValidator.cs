using eShopMonolith.Application.Requests.Order;
using eShopMonolith.Domain.ValueObjects;
using FluentValidation;

namespace eShopMonolith.Application.Validations.Order;

public sealed class CheckoutRequestValidator : AbstractValidator<CheckoutRequest>
{
    public CheckoutRequestValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().WithMessage("Full name is required.").MaximumLength(DeliveryAddress.FullNameMaxLength);
        RuleFor(x => x.Street).NotEmpty().WithMessage("Street is required.").MaximumLength(DeliveryAddress.StreetMaxLength);
        RuleFor(x => x.City).NotEmpty().WithMessage("City is required.").MaximumLength(DeliveryAddress.CityMaxLength);
        RuleFor(x => x.PostalCode).NotEmpty().WithMessage("Postal code is required.").MaximumLength(DeliveryAddress.PostalCodeMaxLength);
        RuleFor(x => x.Country).NotEmpty().WithMessage("Country is required.").MaximumLength(DeliveryAddress.CountryMaxLength);
        RuleFor(x => x.Phone)
            .NotEmpty().WithMessage("Phone is required.")
            .MaximumLength(DeliveryAddress.PhoneMaxLength)
            .Matches(@"^\+?[0-9 ()\-/]{6,}$").WithMessage("Enter a phone number the courier can call.");
        RuleFor(x => x.PaymentMethod).IsInEnum().WithMessage("Choose how you want to pay.");
        RuleFor(x => x.PaymentChannel).IsInEnum().WithMessage("Choose how you want to pay.");
    }
}
