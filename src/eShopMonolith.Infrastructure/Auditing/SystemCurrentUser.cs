using eShopMonolith.Application.Auditing;
using eShopMonolith.Application.Interfaces;

namespace eShopMonolith.Infrastructure.Auditing;

/// <summary>
/// The actor when the host registered no <see cref="ICurrentUser"/> of its own (the EF tools, a host without HTTP):
/// always the system. The web app replaces it with one that reads the request's user.
/// </summary>
internal sealed class SystemCurrentUser : ICurrentUser
{
    public string? UserId => null;

    public AuditActorKind ActorKind => AuditActorKind.System;

    public AuditChannel Channel => AuditChannel.Background;
}
