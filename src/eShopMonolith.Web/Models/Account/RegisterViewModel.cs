using System.ComponentModel.DataAnnotations;
using DisplayNameRules = eShopMonolith.Domain.ValueObjects.DisplayName;

namespace eShopMonolith.Web.Models.Account;

/// <summary>Registration form. DataAnnotations are for browser-side UX only; <c>RegisterRequestValidator</c> decides.</summary>
public sealed class RegisterViewModel
{
    [Required(ErrorMessage = "Display name is required.")]
    [StringLength(DisplayNameRules.MaxLength, MinimumLength = DisplayNameRules.MinLength,
        ErrorMessage = "Display name must be between {2} and {1} characters long.")]
    [Display(Name = "Display name")]
    public string? DisplayName { get; set; }

    [Required(ErrorMessage = "Email is required.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [Display(Name = "Email")]
    public string? Email { get; set; }

    [Required(ErrorMessage = "Password is required.")]
    [DataType(DataType.Password)]
    [Display(Name = "Password")]
    public string? Password { get; set; }

    [Compare(nameof(Password), ErrorMessage = "The passwords do not match.")]
    [DataType(DataType.Password)]
    [Display(Name = "Confirm password")]
    public string? ConfirmPassword { get; set; }

    public string? ReturnUrl { get; set; }
}
