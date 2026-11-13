using System.ComponentModel.DataAnnotations;

namespace eShopMonolith.Web.Models.Account;

/// <summary>Form model for "forgot password". DataAnnotations are UX only; <c>ForgotPasswordRequestValidator</c> decides.</summary>
public sealed class ForgotPasswordViewModel
{
    [Required(ErrorMessage = "Email is required.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [Display(Name = "Email")]
    public string? Email { get; set; }
}
