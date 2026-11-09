using System.Globalization;

namespace eShopMonolith.Web.Models.Shared;

/// <summary>Input for the <c>_Pager</c> partial. Keeps the current filters in every page link.</summary>
public sealed class PagerViewModel
{
    public required int Page { get; init; }
    public required int TotalPages { get; init; }
    public required int TotalCount { get; init; }

    /// <summary>Current filter values (search, category...). Null or empty values are left out of the links.</summary>
    public IReadOnlyDictionary<string, string?> RouteValues { get; init; } = new Dictionary<string, string?>();

    public Dictionary<string, string> RouteValuesFor(int page)
    {
        var values = RouteValues
            .Where(pair => !string.IsNullOrEmpty(pair.Value))
            .ToDictionary(pair => pair.Key, pair => pair.Value!);
        values["page"] = page.ToString(CultureInfo.InvariantCulture);
        return values;
    }
}
