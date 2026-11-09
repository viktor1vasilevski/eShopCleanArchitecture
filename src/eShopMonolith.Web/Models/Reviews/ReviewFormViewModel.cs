using System.ComponentModel.DataAnnotations;
using RatingRules = eShopMonolith.Domain.ValueObjects.Rating;
using ReviewEntity = eShopMonolith.Domain.Entities.Review;

namespace eShopMonolith.Web.Models.Reviews;

/// <summary>Write or edit a review. DataAnnotations are for browser-side UX only; <c>ReviewRequestValidator</c> decides.</summary>
public sealed class ReviewFormViewModel
{
    [Required(ErrorMessage = "Choose a rating from 1 to 5 stars.")]
    [Range(RatingRules.Min, RatingRules.Max, ErrorMessage = "Choose a rating from 1 to 5 stars.")]
    public int? Rating { get; set; }

    [StringLength(ReviewEntity.TitleMaxLength)]
    [Display(Name = "Title (optional)")]
    public string? Title { get; set; }

    [Required(ErrorMessage = "Review text is required.")]
    [StringLength(ReviewEntity.TextMaxLength)]
    [DataType(DataType.MultilineText)]
    [Display(Name = "Your review")]
    public string? Text { get; set; }

    /// <summary>Read-only; not posted back.</summary>
    public Guid ProductId { get; set; }

    /// <summary>Read-only; not posted back.</summary>
    public string ProductName { get; set; } = string.Empty;

    /// <summary>Edit only: the review was approved and editing sends it back to moderation.</summary>
    public bool WasApproved { get; set; }
}
