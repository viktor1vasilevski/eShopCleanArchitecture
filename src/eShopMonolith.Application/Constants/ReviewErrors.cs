using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Exceptions;

namespace eShopMonolith.Application.Constants;

public static class ReviewErrors
{
    public static readonly Error NotFound = new("Review.NotFound", "The review was not found.");

    public static readonly Error AlreadyReviewed = new(
        "Review.AlreadyReviewed", "You have already reviewed this product. You can edit your review instead.");

    /// <summary>Same code as the domain rule, so a missing and a hidden product look alike.</summary>
    public static readonly Error ProductNotAvailable = new(
        DomainErrorCodes.ReviewProductNotAvailable, "This product cannot be reviewed.");

    public static readonly Error NotACustomer = new(
        "Review.NotACustomer", "Only customers can write reviews.");
}
