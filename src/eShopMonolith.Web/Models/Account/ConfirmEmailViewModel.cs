namespace eShopMonolith.Web.Models.Account;

/// <summary>The values from the confirmation link, posted back by the page's button (hidden fields).</summary>
public sealed class ConfirmEmailViewModel
{
    public string? UserId { get; set; }

    public string? Token { get; set; }
}
