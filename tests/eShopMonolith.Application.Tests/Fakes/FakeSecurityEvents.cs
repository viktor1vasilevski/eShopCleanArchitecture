using eShopMonolith.Application.Auditing;
using eShopMonolith.Application.Interfaces;

namespace eShopMonolith.Application.Tests.Fakes;

/// <summary>Keeps the recorded security events; <c>ActorUserId</c> is <c>null</c> for "the current user".</summary>
internal sealed class FakeSecurityEvents : ISecurityEvents
{
    public List<(AuditAction Action, string EntityType, Guid EntityId, string? ActorUserId)> Recorded { get; } = [];

    public void Record(AuditAction action, string entityType, Guid entityId) =>
        Recorded.Add((action, entityType, entityId, null));

    public void Record(AuditAction action, string entityType, Guid entityId, string actorUserId, AuditActorKind actorKind) =>
        Recorded.Add((action, entityType, entityId, actorUserId));
}
