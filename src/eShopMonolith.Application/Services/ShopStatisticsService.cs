using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Responses.Statistics;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Domain.ValueObjects;

namespace eShopMonolith.Application.Services;

internal sealed class ShopStatisticsService(
    IOrderRepository orders,
    IProductRepository products,
    IReviewRepository reviews,
    TimeProvider timeProvider) : IShopStatisticsService
{
    // One query after the other: they share one DbContext.
    public async Task<ShopStatisticsResponse> GetAsync(CancellationToken cancellationToken = default) =>
        new(
            await GetSalesAsync(cancellationToken),
            await GetOrdersByStatusAsync(cancellationToken),
            await GetStockLevelsAsync(cancellationToken),
            await GetRatingsAsync(cancellationToken));

    private async Task<IReadOnlyList<DailySalesResponse>> GetSalesAsync(CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        var firstDay = today.AddDays(1 - ShopStatisticsResponse.SalesDays);
        var fromUtc = firstDay.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

        // A month of a small shop's orders is little enough to sum here; SQL would need a date-only key per row.
        var placed = await orders.GetAsync(
            o => new { o.CreatedAtUtc, o.Total },
            // An order that waits for its payment may never be paid.
            o => o.CreatedAtUtc >= fromUtc && o.Status != OrderStatus.Cancelled && o.Status != OrderStatus.AwaitingPayment,
            cancellationToken: cancellationToken);
        var byDay = placed
            .GroupBy(o => DateOnly.FromDateTime(o.CreatedAtUtc))
            .ToDictionary(g => g.Key, g => (Count: g.Count(), Revenue: g.Sum(o => o.Total)));

        return [.. Enumerable.Range(0, ShopStatisticsResponse.SalesDays)
            .Select(firstDay.AddDays)
            .Select(day => byDay.TryGetValue(day, out var sales)
                ? new DailySalesResponse(day, sales.Count, sales.Revenue)
                : new DailySalesResponse(day, 0, 0m))];
    }

    private async Task<IReadOnlyList<OrderStatusCountResponse>> GetOrdersByStatusAsync(CancellationToken cancellationToken)
    {
        var counts = await orders.CountByAsync(o => o.Status, cancellationToken: cancellationToken);
        return [.. Enum.GetValues<OrderStatus>().Select(s => new OrderStatusCountResponse(s, counts.GetValueOrDefault(s)))];
    }

    private async Task<StockLevelsResponse> GetStockLevelsAsync(CancellationToken cancellationToken)
    {
        const int low = StockLevelsResponse.LowStockLimit;
        return new StockLevelsResponse(
            await products.CountAsync(p => p.IsActive && p.Stock.Value > low, cancellationToken),
            await products.CountAsync(p => p.IsActive && p.Stock.Value > 0 && p.Stock.Value <= low, cancellationToken),
            await products.CountAsync(p => p.IsActive && p.Stock.Value == 0, cancellationToken));
    }

    private async Task<IReadOnlyList<RatingCountResponse>> GetRatingsAsync(CancellationToken cancellationToken)
    {
        var counts = await reviews.CountByAsync(
            r => r.Rating.Value, r => r.Status == ReviewStatus.Approved, cancellationToken);
        return [.. Enumerable.Range(Rating.Min, Rating.Max - Rating.Min + 1)
            .Reverse()
            .Select(stars => new RatingCountResponse(stars, counts.GetValueOrDefault(stars)))];
    }
}
