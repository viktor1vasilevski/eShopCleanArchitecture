using eShopMonolith.Application.Auditing;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Infrastructure.Context;

namespace eShopMonolith.Infrastructure.Auditing;

internal sealed class SecurityEvents(AppDbContext db, ICurrentUser currentUser, TimeProvider timeProvider) : ISecurityEvents
{
    public void Record(AuditAction action, string entityType, Guid entityId) =>
        db.Add(AuditEntry.Create(action, entityType, entityId, [], currentUser, UtcNow));

    public void Record(AuditAction action, string entityType, Guid entityId, string actorUserId, AuditActorKind actorKind) =>
        db.Add(AuditEntry.Create(action, entityType, entityId, [], actorUserId, actorKind, currentUser.Channel, UtcNow));

    private DateTime UtcNow => timeProvider.GetUtcNow().UtcDateTime;
}
