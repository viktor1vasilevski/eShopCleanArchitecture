using eShopMonolith.Application.Requests.Order;
using eShopMonolith.Application.Validations.Order;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Domain.ValueObjects;
using FluentValidation.TestHelper;

namespace eShopMonolith.Application.Tests.Validations;

public sealed class CheckoutRequestValidatorTests
{
    private static readonly CheckoutRequest Valid = new("Ana Petrovska", "Partizanska 1", "Skopje", "1000", "North Macedonia", "+389 70 123 456", PaymentMethod.OnDelivery);

    private readonly CheckoutRequestValidator _validator = new();

    [Fact]
    public void Valid_request_passes() =>
        _validator.TestValidate(Valid).ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void Every_field_is_required()
    {
        var result = _validator.TestValidate(new CheckoutRequest("", "", "", "", "", "", default));

        result.ShouldHaveValidationErrorFor(x => x.FullName).WithErrorMessage("Full name is required.");
        result.ShouldHaveValidationErrorFor(x => x.Street).WithErrorMessage("Street is required.");
        result.ShouldHaveValidationErrorFor(x => x.City).WithErrorMessage("City is required.");
        result.ShouldHaveValidationErrorFor(x => x.PostalCode).WithErrorMessage("Postal code is required.");
        result.ShouldHaveValidationErrorFor(x => x.Country).WithErrorMessage("Country is required.");
        result.ShouldHaveValidationErrorFor(x => x.Phone).WithErrorMessage("Phone is required.");
    }

    public static TheoryData<string, int> Limits => new()
    {
        { nameof(CheckoutRequest.FullName), DeliveryAddress.FullNameMaxLength },
        { nameof(CheckoutRequest.Street), DeliveryAddress.StreetMaxLength },
        { nameof(CheckoutRequest.City), DeliveryAddress.CityMaxLength },
        { nameof(CheckoutRequest.PostalCode), DeliveryAddress.PostalCodeMaxLength },
        { nameof(CheckoutRequest.Country), DeliveryAddress.CountryMaxLength },
    };

    [Theory]
    [MemberData(nameof(Limits))]
    public void Field_may_be_as_long_as_the_limit_but_not_longer(string field, int maxLength)
    {
        _validator.TestValidate(With(field, Text.OfLength(maxLength))).ShouldNotHaveAnyValidationErrors();
        _validator.TestValidate(With(field, Text.OfLength(maxLength + 1))).ShouldHaveValidationErrorFor(field);
    }

    [Theory]
    [InlineData("+389 70 123 456")]
    [InlineData("070123456")]
    [InlineData("(02) 312-456")]
    [InlineData("070/123-456")]
    [InlineData("123456")] // the shortest a phone number may be
    public void Phone_numbers_a_courier_can_call_pass(string phone) =>
        _validator.TestValidate(Valid with { Phone = phone }).ShouldNotHaveAnyValidationErrors();

    [Theory]
    [InlineData("12345")] // too short
    [InlineData("070 abc 456")] // letters
    [InlineData("070.123.456")] // dots are not allowed
    [InlineData("389+70123456")] // "+" only at the start
    public void Phone_numbers_a_courier_cannot_call_fail(string phone) =>
        _validator.TestValidate(Valid with { Phone = phone })
            .ShouldHaveValidationErrorFor(x => x.Phone).WithErrorMessage("Enter a phone number the courier can call.");

    [Fact]
    public void Phone_may_be_as_long_as_the_limit_but_not_longer()
    {
        _validator.TestValidate(Valid with { Phone = new string('1', DeliveryAddress.PhoneMaxLength) })
            .ShouldNotHaveAnyValidationErrors();
        _validator.TestValidate(Valid with { Phone = new string('1', DeliveryAddress.PhoneMaxLength + 1) })
            .ShouldHaveValidationErrorFor(x => x.Phone);
    }

    private static CheckoutRequest With(string field, string value) => field switch
    {
        nameof(CheckoutRequest.FullName) => Valid with { FullName = value },
        nameof(CheckoutRequest.Street) => Valid with { Street = value },
        nameof(CheckoutRequest.City) => Valid with { City = value },
        nameof(CheckoutRequest.PostalCode) => Valid with { PostalCode = value },
        nameof(CheckoutRequest.Country) => Valid with { Country = value },
        _ => throw new ArgumentOutOfRangeException(nameof(field), field, "Not a text field of the address."),
    };

    [Theory]
    [InlineData(PaymentMethod.OnDelivery, true)]
    [InlineData(PaymentMethod.Online, true)]
    [InlineData((PaymentMethod)0, false)]
    [InlineData((PaymentMethod)99, false)]
    public void The_payment_method_must_be_a_known_one(PaymentMethod method, bool valid) =>
        Assert.Equal(valid, _validator.TestValidate(Valid with { PaymentMethod = method }).IsValid);

    [Theory]
    [InlineData(PaymentChannel.ProviderPage, true)]
    [InlineData(PaymentChannel.Card, true)]
    [InlineData((PaymentChannel)0, false)]
    [InlineData((PaymentChannel)99, false)]
    public void The_place_to_pay_must_be_a_known_one(PaymentChannel channel, bool valid) =>
        Assert.Equal(valid, _validator.TestValidate(Valid with { PaymentChannel = channel }).IsValid);
}
