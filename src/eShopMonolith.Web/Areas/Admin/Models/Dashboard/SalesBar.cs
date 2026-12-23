using System.Globalization;
using eShopMonolith.Application.Responses.Statistics;
using eShopMonolith.Domain.Constants;

namespace eShopMonolith.Web.Areas.Admin.Models.Dashboard;

/// <summary>One day's column; the numbers are viewBox units of <see cref="SalesChartViewModel"/>.</summary>
/// <param name="SlotX">The whole day's width is the hover target, not only the (maybe tiny) column.</param>
public sealed record SalesBar(DailySalesResponse Day, string X, string Y, string Width, string Height, string SlotX, string SlotWidth)
{
    public string Tip => string.Create(CultureInfo.CurrentCulture,
        $"{Day.Date:d MMM}: {Day.OrderCount} {(Day.OrderCount == 1 ? "order" : "orders")} · {ShopCurrency.Format(Day.Revenue)}");
}
