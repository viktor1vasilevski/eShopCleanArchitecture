using eShopMonolith.Application.Auditing;
using eShopMonolith.Application.Requests.Shared;

namespace eShopMonolith.Application.Requests.Activity;

/// <summary>The admin's activity page: newest first; every filter is optional (<c>null</c> = all).</summary>
public sealed record ActivityListRequest : PagedRequest
{
    /// <summary>The entity's class name, e.g. "Product".</summary>
    public string? EntityType { get; init; }

    public Guid? EntityId { get; init; }

    /// <summary>Changes made by this Identity user.</summary>
    public string? ActorUserId { get; init; }

    public AuditChannel? Channel { get; init; }

    /// <summary>At or after this moment (UTC, inclusive).</summary>
    public DateTime? FromUtc { get; init; }

    /// <summary>Before this moment (UTC, exclusive), like the order list.</summary>
    public DateTime? ToUtc { get; init; }
}
