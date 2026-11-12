using System.ComponentModel.DataAnnotations;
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
