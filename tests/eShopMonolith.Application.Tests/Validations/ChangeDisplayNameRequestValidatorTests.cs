using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Application.Validations.Account;
using eShopMonolith.Domain.ValueObjects;
using FluentValidation.TestHelper;

namespace eShopMonolith.Application.Tests.Validations;

/// <summary>Also the full test of the shared display-name rule (<c>DisplayNameRuleExtensions</c>).</summary>
public sealed class ChangeDisplayNameRequestValidatorTests
{
    private readonly ChangeDisplayNameRequestValidator _validator = new();

    [Fact]
    public void Valid_request_passes() =>
        _validator.TestValidate(new ChangeDisplayNameRequest("Ana")).ShouldNotHaveAnyValidationErrors();

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Display_name_is_required(string displayName) =>
        _validator.TestValidate(new ChangeDisplayNameRequest(displayName))
            .ShouldHaveValidationErrorFor(x => x.DisplayName).WithErrorMessage("Display name is required.");

    [Fact]
    public void Display_name_has_a_minimum_length_after_trimming()
    {
        _validator.TestValidate(new ChangeDisplayNameRequest(Text.OfLength(DisplayName.MinLength)))
            .ShouldNotHaveAnyValidationErrors();

        // Long enough with the spaces, too short without them – the domain trims, so the rule does too.
        _validator.TestValidate(new ChangeDisplayNameRequest($"  {Text.OfLength(DisplayName.MinLength - 1)}  "))
            .ShouldHaveValidationErrorFor(x => x.DisplayName)
            .WithErrorMessage($"Display name must be at least {DisplayName.MinLength} characters long.");
    }

    [Fact]
    public void Display_name_has_a_maximum_length_after_trimming()
    {
        // Longer than the limit only because of the spaces: fine, they are trimmed away.
        _validator.TestValidate(new ChangeDisplayNameRequest($"  {Text.OfLength(DisplayName.MaxLength)}  "))
            .ShouldNotHaveAnyValidationErrors();

        _validator.TestValidate(new ChangeDisplayNameRequest(Text.OfLength(DisplayName.MaxLength + 1)))
            .ShouldHaveValidationErrorFor(x => x.DisplayName)
            .WithErrorMessage($"Display name cannot be longer than {DisplayName.MaxLength} characters.");
    }
}
