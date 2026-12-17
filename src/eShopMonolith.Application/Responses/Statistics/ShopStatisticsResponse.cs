using eShopMonolith.Domain.Enums;

namespace eShopMonolith.Application.Responses.Statistics;

/// <summary>The figures behind the dashboard's charts. Every list is complete: a day or value with nothing has 0.</summary>
/// <param name="Sales">The last <see cref="SalesDays"/> UTC days, oldest first, today last.</param>
/// <param name="OrdersByStatus">Every status, in the order of <see cref="OrderStatus"/>.</param>
/// <param name="Ratings">Approved reviews, 5 stars first.</param>
public sealed record ShopStatisticsResponse(
    IReadOnlyList<DailySalesResponse> Sales,
    IReadOnlyList<OrderStatusCountResponse> OrdersByStatus,
    StockLevelsResponse Stock,
    IReadOnlyList<RatingCountResponse> Ratings)
{
    public const int SalesDays = 30;

    public int SalesOrderCount => Sales.Sum(d => d.OrderCount);

    public decimal SalesRevenue => Sales.Sum(d => d.Revenue);

    public int OrderCount => OrdersByStatus.Sum(s => s.Count);

    public int ReviewCount => Ratings.Sum(r => r.Count);
}
