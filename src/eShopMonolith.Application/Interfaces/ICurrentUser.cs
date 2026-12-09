using eShopMonolith.Application.Auditing;

namespace eShopMonolith.Application.Interfaces;

/// <summary>Who is acting, for the audit trail; outside a request, the system. Keeps <c>HttpContext</c> in Web.</summary>
public interface ICurrentUser
{
    /// <summary><c>null</c> for a visitor or the system.</summary>
    string? UserId { get; }

    AuditActorKind ActorKind { get; }

    AuditChannel Channel { get; }
}
