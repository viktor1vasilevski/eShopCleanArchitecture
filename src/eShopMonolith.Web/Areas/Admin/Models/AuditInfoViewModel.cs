namespace eShopMonolith.Web.Areas.Admin.Models;

/// <summary>When a row was created and last changed (UTC), shown on edit pages, with a link to its full history.</summary>
public sealed record AuditInfoViewModel(Guid EntityId, DateTime CreatedAtUtc, DateTime? UpdatedAtUtc);
