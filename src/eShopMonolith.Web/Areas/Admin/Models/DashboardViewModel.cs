using eShopMonolith.Application.Responses.Product;

namespace eShopMonolith.Web.Areas.Admin.Models;

public sealed record DashboardViewModel(CatalogStatsResponse Catalog, int PendingReviewCount, int OrdersToShipCount, int CustomerCount);
