using eShopMonolith.Application.Responses.Statistics;

namespace eShopMonolith.Application.Interfaces;

/// <summary>Sales, orders, stock and ratings for the admin dashboard.</summary>
public interface IShopStatisticsService
{
    Task<ShopStatisticsResponse> GetAsync(CancellationToken cancellationToken = default);
}
