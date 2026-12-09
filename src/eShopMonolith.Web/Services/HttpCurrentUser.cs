using eShopMonolith.Application.Auditing;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Domain.Constants;
using eShopMonolith.Web.Extensions;
using eShopMonolith.Web.Mcp.OAuth;

namespace eShopMonolith.Web.Services;

/// <summary>
/// No request: the system. A singleton over <see cref="IHttpContextAccessor"/> (async-local), because the EF
/// interceptor that asks it is one too.
/// </summary>
internal sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public string? UserId => SignedIn?.GetUserId();

    public AuditActorKind ActorKind => accessor.HttpContext is null
        ? AuditActorKind.System
        : SignedIn switch
        {
            null => AuditActorKind.Anonymous,
            var user when user.IsInRole(Roles.Admin) => AuditActorKind.Admin,
            _ => AuditActorKind.Customer,
        };

    public AuditChannel Channel => accessor.HttpContext is null
        ? AuditChannel.Background
        : SignedIn?.HasClaim(McpOAuthAuthenticationHandler.AuthMethodClaim, McpOAuthAuthenticationHandler.AuthMethodValue) == true
            ? AuditChannel.Mcp
            : AuditChannel.Web;

    private System.Security.Claims.ClaimsPrincipal? SignedIn =>
        accessor.HttpContext?.User is { Identity.IsAuthenticated: true } user ? user : null;
}
