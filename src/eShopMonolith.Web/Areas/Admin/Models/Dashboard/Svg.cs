using System.Globalization;

namespace eShopMonolith.Web.Areas.Admin.Models.Dashboard;

internal static class Svg
{
    /// <summary>SVG wants "12.5" whatever the culture of the request.</summary>
    public static string Number(double value) => Math.Round(value, 2).ToString("0.##", CultureInfo.InvariantCulture);
}
