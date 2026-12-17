using eShopMonolith.Application.Responses.Product;
using eShopMonolith.Application.Responses.Statistics;

namespace eShopMonolith.Web.Areas.Admin.Models;

public sealed record DashboardViewModel(
    CatalogStatsResponse Catalog, int PendingReviewCount, int OrdersToShipCount, int CustomerCount, ShopStatisticsResponse Statistics);
