using System.ComponentModel.DataAnnotations;

namespace eShopMonolith.Web.Models.Account;

/// <summary>
/// Form model for the login page. The DataAnnotations here drive browser-side validation (UX only);
/// the authoritative rules are in <c>LoginRequestValidator</c> (FluentValidation, server-side).
/// Properties are nullable because MVC binds empty form fields as null.
/// </summary>
public sealed class LoginViewModel
{
    [Required(ErrorMessage = "Email is required.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [Display(Name = "Email")]
    public string? Email { get; set; }

    [Required(ErrorMessage = "Password is required.")]
    [DataType(DataType.Password)]
    [Display(Name = "Password")]
    public string? Password { get; set; }

    [Display(Name = "Remember me")]
    public bool RememberMe { get; set; }

    public string? ReturnUrl { get; set; }
}
