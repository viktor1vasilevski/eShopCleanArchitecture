namespace eShopMonolith.Web.Options;

/// <summary>Bound from <c>Shop</c>. Settings about the shop itself.</summary>
public sealed class ShopOptions
{
    public const string SectionName = "Shop";

    /// <summary>
    /// The time zone the admin thinks in when entering dates (e.g. "a sale from 1 December"), as an IANA id.
    /// Dates are stored in UTC; only forms and labels use this zone.
    /// </summary>
    public string TimeZone { get; set; } = "Europe/Skopje";

    /// <summary>
    /// The shop's address as customers reach it, e.g. <c>https://app-eshopmonolith-dev-xxxx.azurewebsites.net</c>. The
    /// links in e-mails start with it: they are written by the background sender, which has no request to take the
    /// host from (and a request's <c>Host</c> header is chosen by the client). Required; set by Bicep in Azure.
    /// </summary>
    public Uri? PublicBaseUrl { get; set; }
}
