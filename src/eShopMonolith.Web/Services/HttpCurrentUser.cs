using eShopMonolith.Application.Auditing;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Domain.Constants;
using eShopMonolith.Web.Extensions;
using eShopMonolith.Web.Mcp.OAuth;

namespace eShopMonolith.Web.Services;

/// <summary>
/// The actor for the audit trail, read from the current request's user: the role says admin or customer, the
/// <c>auth_method</c> claim of the MCP scheme says "through Claude". No request (the outbox sender, the retention jobs,
/// start-up) → the system, in the background.
/// <para>
/// A singleton over <see cref="IHttpContextAccessor"/> (an async-local): the EF interceptor that asks it is a
/// singleton too, and the answer is always the request that is running right now.
/// </para>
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
