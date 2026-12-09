using eShopMonolith.Application.Auditing;

namespace eShopMonolith.Application.Interfaces;

/// <summary>
/// Audit events the change tracker cannot see (e.g. rows deleted by cascade). Written by the next save, so in the same
/// transaction as the change.
/// </summary>
public interface ISecurityEvents
{
    /// <summary>An event whose actor is the current user (<see cref="ICurrentUser"/>).</summary>
    void Record(AuditAction action, string entityType, Guid entityId);

    /// <summary>For a signed-out request where a token proved who it is (a password reset by link).</summary>
    void Record(AuditAction action, string entityType, Guid entityId, string actorUserId, AuditActorKind actorKind);
}
