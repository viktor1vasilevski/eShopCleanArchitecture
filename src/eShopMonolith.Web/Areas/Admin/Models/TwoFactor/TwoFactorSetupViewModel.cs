using System.ComponentModel.DataAnnotations;

namespace eShopMonolith.Web.Areas.Admin.Models.TwoFactor;

/// <summary>The set-up page: the QR code and key to scan, and the first code that proves it works.</summary>
public sealed class TwoFactorSetupViewModel
{
    /// <summary>The secret as text, for typing it in instead of scanning. Never posted back.</summary>
    public string SharedKey { get; set; } = string.Empty;

    /// <summary>The QR code as a <c>data:</c> PNG. Never posted back.</summary>
    public string QrCodeDataUri { get; set; } = string.Empty;

    [Required(ErrorMessage = "Enter the code from your authenticator app.")]
    [Display(Name = "Code from the app")]
    public string? Code { get; set; }
}
