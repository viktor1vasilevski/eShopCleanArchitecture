using eShopMonolith.Application.Requests.Discount;
using eShopMonolith.Application.Validations.Discount;
using eShopMonolith.Domain.Enums;
using FluentValidation.TestHelper;

namespace eShopMonolith.Application.Tests.Validations;

/// <summary>The shared discount rules are tested in full in <see cref="CreateDiscountRequestValidatorTests"/>.</summary>
public sealed class UpdateDiscountRequestValidatorTests
{
    private static readonly DateTime Start = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

    private static readonly UpdateDiscountRequest Valid = new(
        "Winter sale", DiscountType.Percentage, 20, DiscountScope.Category, Guid.NewGuid(), Start, null, "AAAAAAAAB9E=");

    private readonly UpdateDiscountRequestValidator _validator = new();

    [Fact]
    public void Valid_request_passes() =>
        _validator.TestValidate(Valid).ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void Concurrency_token_is_required() =>
        _validator.TestValidate(Valid with { ConcurrencyToken = "" }).ShouldHaveValidationErrorFor(x => x.ConcurrencyToken);

    [Fact]
    public void The_shared_discount_rules_apply()
    {
        var result = _validator.TestValidate(Valid with { Name = "", Value = 0, TargetId = Guid.Empty, EndsAtUtc = Start });

        result.ShouldHaveValidationErrorFor(x => x.Name);
        result.ShouldHaveValidationErrorFor(x => x.Value);
        result.ShouldHaveValidationErrorFor(x => x.TargetId);
        result.ShouldHaveValidationErrorFor(x => x.EndsAtUtc);
    }
}
