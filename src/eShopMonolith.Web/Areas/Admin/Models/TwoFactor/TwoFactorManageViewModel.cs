namespace eShopMonolith.Web.Areas.Admin.Models.TwoFactor;

/// <summary>Two-factor sign-in is on: how many recovery codes are left, and what can be done.</summary>
public sealed class TwoFactorManageViewModel
{
    /// <summary>Fewer than this: the page suggests new codes.</summary>
    public const int FewCodesLeft = 3;

    public int RecoveryCodesLeft { get; init; }
}
