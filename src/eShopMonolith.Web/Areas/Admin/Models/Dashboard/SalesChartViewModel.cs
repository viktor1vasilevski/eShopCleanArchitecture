using System.Globalization;
using eShopMonolith.Application.Responses.Statistics;

namespace eShopMonolith.Web.Areas.Admin.Models.Dashboard;

/// <summary>
/// A column per day. The plot is an SVG stretched to the card (its numbers are viewBox units); the axis labels are
/// HTML around it, so they keep their size on every screen.
/// </summary>
public sealed class SalesChartViewModel
{
    public const int PlotWidth = 300;
    public const int PlotHeight = 100;

    private const double SlotWidth = (double)PlotWidth / ShopStatisticsResponse.SalesDays;
    private const double BarWidth = SlotWidth * 0.6;

    // Even the smallest sale stays visible next to a big one.
    private const double MinBarHeight = 1.5;

    private SalesChartViewModel(IReadOnlyList<SalesBar> bars, decimal axisMax)
    {
        Bars = bars;
        AxisMax = axisMax;
    }

    public IReadOnlyList<SalesBar> Bars { get; }

    /// <summary>The top of the axis: a round number at or above the best day. 0 when nothing was sold.</summary>
    public decimal AxisMax { get; }

    public bool HasSales => AxisMax > 0;

    public string AxisLabel(decimal value) => value.ToString(AxisMax >= 10 ? "N0" : "N2", CultureInfo.CurrentCulture);

    public static SalesChartViewModel From(IReadOnlyList<DailySalesResponse> days)
    {
        var axisMax = NiceCeiling(days.Count == 0 ? 0 : days.Max(d => d.Revenue));
        var bars = days.Select((day, i) =>
        {
            var height = day.Revenue <= 0 || axisMax == 0
                ? 0
                : Math.Max(MinBarHeight, (double)(day.Revenue / axisMax) * PlotHeight);
            return new SalesBar(
                day,
                X: Svg.Number(i * SlotWidth + (SlotWidth - BarWidth) / 2),
                Y: Svg.Number(PlotHeight - height),
                Width: Svg.Number(BarWidth),
                Height: Svg.Number(height),
                SlotX: Svg.Number(i * SlotWidth),
                SlotWidth: Svg.Number(SlotWidth));
        }).ToList();
        return new SalesChartViewModel(bars, axisMax);
    }

    /// <summary>1, 2, 2.5 or 5 times a power of ten: axis labels people can read at a glance.</summary>
    public static decimal NiceCeiling(decimal value)
    {
        if (value <= 0)
            return 0;

        var magnitude = (decimal)Math.Pow(10, Math.Floor(Math.Log10((double)value)));
        foreach (var step in new[] { 1m, 2m, 2.5m, 5m })
        {
            if (step * magnitude >= value)
                return step * magnitude;
        }

        return 10m * magnitude;
    }
}
