using System.Globalization;

namespace eShopMonolith.Web.Areas.Admin.Models.Dashboard;

/// <param name="DashArray">Null for an empty segment: it is not drawn.</param>
public sealed record DonutArc(DonutSegment Segment, string? DashArray, string? DashOffset, double Share)
{
    public string Percent => Share.ToString("0", CultureInfo.CurrentCulture) + "%";

    public string Tip => $"{Segment.Label}: {Segment.Count} ({Percent})";
}
