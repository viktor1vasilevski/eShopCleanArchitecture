using eShopMonolith.Application.Responses.Product;

namespace eShopMonolith.Web.Areas.Admin.Models;

/// <summary>When a row was created and last changed (UTC), shown on edit pages.</summary>
public sealed record AuditInfoViewModel(DateTime CreatedAtUtc, DateTime? UpdatedAtUtc);

public sealed record DashboardViewModel(CatalogStatsResponse Catalog, int PendingReviewCount, int OrdersToShipCount, int CustomerCount);
