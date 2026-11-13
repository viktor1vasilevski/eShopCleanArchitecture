using System.ComponentModel.DataAnnotations;

namespace eShopMonolith.Web.Models.Account;

/// <summary>
/// Form model for the reset page. The user id and token come from the e-mail link and travel in hidden fields.
/// DataAnnotations are UX only; <c>ResetPasswordRequestValidator</c> and the Identity password policy decide.
/// </summary>
public sealed class ResetPasswordViewModel
{
    public string? UserId { get; set; }

    public string? Token { get; set; }

    [Required(ErrorMessage = "New password is required.")]
    [DataType(DataType.Password)]
    [Display(Name = "New password")]
    public string? NewPassword { get; set; }

    [Compare(nameof(NewPassword), ErrorMessage = "The new passwords do not match.")]
    [DataType(DataType.Password)]
    [Display(Name = "Confirm new password")]
    public string? ConfirmNewPassword { get; set; }
}
