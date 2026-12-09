namespace eShopMonolith.Web.Options;

/// <summary>Bound from <c>Shop</c>.</summary>
public sealed class ShopOptions
{
    public const string SectionName = "Shop";

    /// <summary>IANA id of the zone the admin thinks in. Dates are stored in UTC; only forms and labels use it.</summary>
    public string TimeZone { get; set; } = "Europe/Skopje";

    /// <summary>
    /// The start of every absolute link: the background sender has no request, and a request's <c>Host</c> is chosen by
    /// the client. Required; set by Bicep in Azure.
    /// </summary>
    public Uri? PublicBaseUrl { get; set; }
}
