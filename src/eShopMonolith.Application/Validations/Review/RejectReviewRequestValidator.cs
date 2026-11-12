using eShopMonolith.Application.Requests.Review;
using FluentValidation;
using ReviewEntity = eShopMonolith.Domain.Entities.Review;

namespace eShopMonolith.Application.Validations.Review;

public sealed class RejectReviewRequestValidator : AbstractValidator<RejectReviewRequest>
{
    public RejectReviewRequestValidator()
    {
        RuleFor(x => x.Reason).MaximumLength(ReviewEntity.RejectionReasonMaxLength);
        RuleFor(x => x.ConcurrencyToken).NotEmpty();
    }
}
