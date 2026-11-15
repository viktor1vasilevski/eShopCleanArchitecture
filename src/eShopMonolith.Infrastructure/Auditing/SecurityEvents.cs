using eShopMonolith.Application.Auditing;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Infrastructure.Context;

namespace eShopMonolith.Infrastructure.Auditing;

/// <summary>
/// Adds a security event (<see cref="AuditEntry"/>) to the unit of work; the next save writes it in the same transaction
/// as the change (Phase 21: the port the account rules in Application use).
/// </summary>
internal sealed class SecurityEvents(AppDbContext db, ICurrentUser currentUser, TimeProvider timeProvider) : ISecurityEvents
{
    public void Record(AuditAction action, string entityType, Guid entityId) =>
        db.Add(AuditEntry.Create(action, entityType, entityId, [], currentUser, UtcNow));

    public void Record(AuditAction action, string entityType, Guid entityId, string actorUserId, AuditActorKind actorKind) =>
        db.Add(AuditEntry.Create(action, entityType, entityId, [], actorUserId, actorKind, currentUser.Channel, UtcNow));

    private DateTime UtcNow => timeProvider.GetUtcNow().UtcDateTime;
}
