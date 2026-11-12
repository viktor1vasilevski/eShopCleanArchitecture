using eShopMonolith.Application.Requests.Review;
using eShopMonolith.Application.Validations.Review;
using eShopMonolith.Domain.Entities;
using FluentValidation.TestHelper;

namespace eShopMonolith.Application.Tests.Validations;

public sealed class RejectReviewRequestValidatorTests
{
    private static readonly RejectReviewRequest Valid = new("Contains a link to another shop.", "AAAAAAAAB9E=");

    private readonly RejectReviewRequestValidator _validator = new();

    [Fact]
    public void Valid_request_passes() =>
        _validator.TestValidate(Valid).ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void Reason_is_optional() =>
        _validator.TestValidate(Valid with { Reason = null }).ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void Reason_may_be_as_long_as_the_limit_but_not_longer()
    {
        _validator.TestValidate(Valid with { Reason = Text.OfLength(Review.RejectionReasonMaxLength) })
            .ShouldNotHaveAnyValidationErrors();
        _validator.TestValidate(Valid with { Reason = Text.OfLength(Review.RejectionReasonMaxLength + 1) })
            .ShouldHaveValidationErrorFor(x => x.Reason);
    }

    [Fact]
    public void Concurrency_token_is_required() =>
        _validator.TestValidate(Valid with { ConcurrencyToken = "" }).ShouldHaveValidationErrorFor(x => x.ConcurrencyToken);
}
