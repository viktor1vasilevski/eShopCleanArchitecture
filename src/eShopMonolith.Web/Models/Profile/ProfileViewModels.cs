using System.ComponentModel.DataAnnotations;
using eShopMonolith.Application.Responses.Review;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Web.Models.Shared;
using DisplayNameRules = eShopMonolith.Domain.ValueObjects.DisplayName;

namespace eShopMonolith.Web.Models.Profile;

/// <summary>The profile page: e-mail (read-only) and the display name form.</summary>
public sealed class DisplayNameViewModel
{
    [Required(ErrorMessage = "Display name is required.")]
    [StringLength(DisplayNameRules.MaxLength, MinimumLength = DisplayNameRules.MinLength,
        ErrorMessage = "Display name must be between {2} and {1} characters long.")]
    [Display(Name = "Display name")]
    public string? DisplayName { get; set; }

    /// <summary>Read-only; not posted back.</summary>
    public string? Email { get; set; }
}

public sealed class DeleteAccountViewModel
{
    [Required(ErrorMessage = "Enter your password to confirm.")]
    [DataType(DataType.Password)]
    [Display(Name = "Password")]
    public string? Password { get; set; }
}

public sealed class MyReviewsViewModel
{
    public required PagedResult<MyReviewResponse> Reviews { get; init; }

    public PagerViewModel Pager => new()
    {
        Page = Reviews.Page,
        TotalPages = Reviews.TotalPages,
        TotalCount = Reviews.TotalCount,
        RouteValues = new Dictionary<string, string?>(),
    };
}
