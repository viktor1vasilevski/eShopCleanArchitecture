using System.ComponentModel.DataAnnotations;

namespace eShopMonolith.Web.Models.Account;

/// <summary>
/// The second step of a sign-in: the code from the authenticator app, or (if <see cref="IsRecoveryCode"/>) one of the
/// recovery codes. DataAnnotations are UX only; <c>TwoFactorSignInRequestValidator</c> decides.
/// </summary>
public sealed class LoginWithCodeViewModel
{
    [Required(ErrorMessage = "Enter the code.")]
    [Display(Name = "Code")]
    public string? Code { get; set; }

    /// <summary>"Remember me" from the password step, carried over to the sign-in cookie.</summary>
    public bool RememberMe { get; set; }

    /// <summary>"Don't ask for a code on this device" (Phase 17). Not offered – and ignored – for a recovery code.</summary>
    [Display(Name = "Don't ask for a code on this device for 30 days")]
    public bool RememberDevice { get; set; }

    public string? ReturnUrl { get; set; }

    /// <summary>Set by the action, never bound from the form.</summary>
    public bool IsRecoveryCode { get; set; }
}
