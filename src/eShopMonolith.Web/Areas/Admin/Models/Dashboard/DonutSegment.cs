namespace eShopMonolith.Web.Areas.Admin.Models.Dashboard;

/// <param name="ColorClass">Picks the colour in admin.css; the legend repeats it next to the name.</param>
/// <param name="Url">Where the legend row leads, if there is a list for it.</param>
/// <param name="Icon">A symbol next to the name, so a state is never told by colour alone.</param>
public sealed record DonutSegment(string Label, int Count, string ColorClass, string? Url = null, string? Icon = null);
