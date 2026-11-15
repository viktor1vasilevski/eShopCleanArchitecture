using eShopMonolith.Application.Auditing;

namespace eShopMonolith.Application.Interfaces;

/// <summary>
/// Security events of the audit trail that the change tracker cannot see by itself (Phase 15) – e.g. an account
/// deletion, whose rows the database deletes by cascade. The event is added to the unit of work and written by the next
/// save, so it is in the same transaction as the change it describes.
/// </summary>
public interface ISecurityEvents
{
    /// <summary>An event whose actor is the current user (<see cref="ICurrentUser"/>).</summary>
    void Record(AuditAction action, string entityType, Guid entityId);

    /// <summary>
    /// An event with an explicitly named actor – for a request that started signed out, where a token proved who it is
    /// (e.g. a password reset by link).
    /// </summary>
    void Record(AuditAction action, string entityType, Guid entityId, string actorUserId, AuditActorKind actorKind);
}
