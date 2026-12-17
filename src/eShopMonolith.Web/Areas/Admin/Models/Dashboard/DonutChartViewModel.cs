namespace eShopMonolith.Web.Areas.Admin.Models.Dashboard;

/// <summary>
/// A ring of arcs. The circle has <c>pathLength="100"</c>, so an arc of 30% is a dash of 30, whatever the radius.
/// </summary>
public sealed class DonutChartViewModel
{
    /// <summary>The surface shows between arcs, so neighbours never touch.</summary>
    private const double Gap = 1.2;

    public DonutChartViewModel(string title, string totalLabel, string emptyText, IReadOnlyList<DonutSegment> segments)
    {
        Title = title;
        TotalLabel = totalLabel;
        EmptyText = emptyText;
        Total = segments.Sum(s => s.Count);

        var drawn = segments.Count(s => s.Count > 0);
        var start = 0.0;
        var arcs = new List<DonutArc>();
        foreach (var segment in segments)
        {
            var share = Total == 0 ? 0 : segment.Count * 100.0 / Total;
            if (segment.Count > 0)
            {
                var length = Math.Max(share - (drawn > 1 ? Gap : 0), 0.5);
                arcs.Add(new DonutArc(segment, Svg.Number(length) + " " + Svg.Number(100 - length), Svg.Number(-start), share));
            }
            else
            {
                arcs.Add(new DonutArc(segment, null, null, 0));
            }

            start += share;
        }

        Arcs = arcs;
    }

    public string Title { get; }

    /// <summary>Under the total in the middle, e.g. "orders".</summary>
    public string TotalLabel { get; }

    public string EmptyText { get; }

    public int Total { get; }

    /// <summary>One per segment, in order; an empty one has no dash and is listed in the legend only.</summary>
    public IReadOnlyList<DonutArc> Arcs { get; }
}
