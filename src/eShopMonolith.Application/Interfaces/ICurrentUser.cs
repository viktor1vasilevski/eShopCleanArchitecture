using eShopMonolith.Application.Auditing;

namespace eShopMonolith.Application.Interfaces;

/// <summary>
/// Who is acting right now, for the audit trail. Implemented in Web from the request's user (role, sign-in method);
/// outside a request it is the system. Application and Infrastructure ask this interface and never see
/// <c>HttpContext</c>.
/// </summary>
public interface ICurrentUser
{
    /// <summary>The Identity user id, or <c>null</c> for a visitor or the system.</summary>
    string? UserId { get; }

    AuditActorKind ActorKind { get; }

    AuditChannel Channel { get; }
}
