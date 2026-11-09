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
}
