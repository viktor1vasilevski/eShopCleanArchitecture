using eShopMonolith.Domain.Enums;
using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Domain.Helpers;
using eShopMonolith.Domain.Primitives;
using eShopMonolith.Domain.ValueObjects;

namespace eShopMonolith.Domain.Entities;

/// <summary>
/// A customer's rating and review of one product. Product and customer are real navigations (plain monolith),
/// so the author's name is not copied onto the review – it is read through <see cref="Customer"/>.
/// Status changes go through intent-named methods that enforce the allowed transitions:
/// <code>
/// Create / Edit ──► Pending ──Approve──► Approved
///                      │  ▲                 │
///                Reject│  └──────Edit───────┤ (an edited review is moderated again)
///                      ▼                    │
///                   Rejected ◄──Reject──────┘
/// </code>
/// </summary>
public sealed class Review : Entity
{
    public const int TitleMaxLength = 100;
    public const int TextMaxLength = 2000;
    public const int RejectionReasonMaxLength = 500;

    public Guid ProductId { get; private set; }
    public Product Product { get; private set; } = null!;

    public Guid CustomerId { get; private set; }
    public Customer Customer { get; private set; } = null!;

    public Rating Rating { get; private set; } = null!;
    public string? Title { get; private set; }
    public string Text { get; private set; } = null!;

    public ReviewStatus Status { get; private set; }

    /// <summary>Why the admin rejected the review; shown to the author only. <c>null</c> unless rejected.</summary>
    public string? RejectionReason { get; private set; }

    public bool IsPublic => Status == ReviewStatus.Approved;

    // For EF Core only.
    private Review() { }

    /// <summary>Creates a review waiting for moderation. A hidden product cannot be reviewed.</summary>
    public static Review Create(Product product, Customer customer, int rating, string? title, string text)
    {
        if (product is null)
            throw new DomainException(DomainErrorCodes.ReviewProductRequired, "Product is required.");
        if (!product.IsActive)
            throw new DomainException(DomainErrorCodes.ReviewProductNotAvailable, "This product cannot be reviewed.");
        if (customer is null)
            throw new DomainException(DomainErrorCodes.ReviewCustomerRequired, "Customer is required.");

        var review = new Review
        {
            Product = product,
            ProductId = product.Id,
            Customer = customer,
            CustomerId = customer.Id,
        };
        review.Edit(rating, title, text);
        return review;
    }

    /// <summary>Changes the content. Any change has to be moderated again, even of an approved review.</summary>
    public void Edit(int rating, string? title, string text)
    {
        Rating = Rating.Create(rating);
        Title = DomainGuard.OptionalText(title, TitleMaxLength, DomainErrorCodes.ReviewTitleTooLong, "Title");
        Text = DomainGuard.OptionalText(text, TextMaxLength, DomainErrorCodes.ReviewTextTooLong, "Review text")
            ?? throw new DomainException(DomainErrorCodes.ReviewTextRequired, "Review text is required.");
        Status = ReviewStatus.Pending;
        RejectionReason = null;
    }

    /// <summary>Makes the review public. Allowed from Pending and Rejected.</summary>
    public void Approve()
    {
        if (Status == ReviewStatus.Approved)
            throw new DomainException(DomainErrorCodes.ReviewAlreadyApproved, "The review is already approved.");

        Status = ReviewStatus.Approved;
        RejectionReason = null;
    }

    /// <summary>Hides the review (also an approved one) and tells the author why. Allowed from Pending and Approved.</summary>
    public void Reject(string? reason)
    {
        if (Status == ReviewStatus.Rejected)
            throw new DomainException(DomainErrorCodes.ReviewAlreadyRejected, "The review is already rejected.");

        RejectionReason = DomainGuard.OptionalText(
            reason, RejectionReasonMaxLength, DomainErrorCodes.ReviewRejectionReasonTooLong, "Reason");
        Status = ReviewStatus.Rejected;
    }
}
