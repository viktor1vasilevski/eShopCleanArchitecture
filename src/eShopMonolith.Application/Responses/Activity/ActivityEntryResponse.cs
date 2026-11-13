using eShopMonolith.Application.Auditing;

namespace eShopMonolith.Application.Responses.Activity;

/// <summary>One entry of the audit trail.</summary>
/// <param name="ActorEmail">The actor's sign-in e-mail, or <c>null</c> (system, visitor, deleted account).</param>
/// <param name="Changes">The changed properties; values only for the non-personal ones (see the audit allow-list).</param>
/// <param name="TraceId">The request's trace id: the <c>OperationId</c> in Application Insights.</param>
public sealed record ActivityEntryResponse(
    Guid Id,
    DateTime OccurredAtUtc,
    string? ActorUserId,
    string? ActorEmail,
    AuditActorKind ActorKind,
    AuditChannel Channel,
    AuditAction Action,
    string EntityType,
    Guid EntityId,
    IReadOnlyList<AuditChange> Changes,
    string? TraceId);
