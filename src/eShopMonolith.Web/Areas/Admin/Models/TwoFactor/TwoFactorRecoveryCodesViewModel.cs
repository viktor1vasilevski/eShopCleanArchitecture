namespace eShopMonolith.Web.Areas.Admin.Models.TwoFactor;

/// <summary>New recovery codes – shown this once, never again.</summary>
public sealed class TwoFactorRecoveryCodesViewModel
{
    public required IReadOnlyList<string> Codes { get; init; }

    /// <summary>Right after two-factor sign-in was turned on (the page then also says so).</summary>
    public bool IsFirstSetup { get; init; }
}
