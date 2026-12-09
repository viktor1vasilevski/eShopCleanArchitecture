using eShopMonolith.Application.Auditing;
using eShopMonolith.Application.Requests.Shared;

namespace eShopMonolith.Application.Requests.Activity;

/// <summary>Newest first; every filter is optional (<c>null</c> = all).</summary>
public sealed record ActivityListRequest : PagedRequest
{
    /// <summary>The entity's class name, e.g. "Product".</summary>
    public string? EntityType { get; init; }

    public Guid? EntityId { get; init; }

    public string? ActorUserId { get; init; }

    public AuditChannel? Channel { get; init; }

    /// <summary>Inclusive.</summary>
    public DateTime? FromUtc { get; init; }

    /// <summary>Exclusive, like the order list.</summary>
    public DateTime? ToUtc { get; init; }
}
