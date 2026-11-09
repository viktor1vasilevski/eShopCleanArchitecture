using eShopMonolith.Application.Requests.Review;
using eShopMonolith.Domain.ValueObjects;
using FluentValidation;
using ReviewEntity = eShopMonolith.Domain.Entities.Review;

namespace eShopMonolith.Application.Validations.Review;

public sealed class ReviewRequestValidator : AbstractValidator<ReviewRequest>
{
    public ReviewRequestValidator()
    {
        RuleFor(x => x.Rating)
            .InclusiveBetween(Rating.Min, Rating.Max)
            .WithMessage($"Choose a rating from {Rating.Min} to {Rating.Max} stars.");

        RuleFor(x => x.Title).MaximumLength(ReviewEntity.TitleMaxLength);

        RuleFor(x => x.Text)
            .Must(t => !string.IsNullOrWhiteSpace(t)).WithMessage("Review text is required.")
            .MaximumLength(ReviewEntity.TextMaxLength);
    }
}

public sealed class RejectReviewRequestValidator : AbstractValidator<RejectReviewRequest>
{
    public RejectReviewRequestValidator()
    {
        RuleFor(x => x.Reason).MaximumLength(ReviewEntity.RejectionReasonMaxLength);
        RuleFor(x => x.ConcurrencyToken).NotEmpty();
    }
}
