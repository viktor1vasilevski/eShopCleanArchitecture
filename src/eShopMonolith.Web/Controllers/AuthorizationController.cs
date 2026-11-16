using System.Security.Claims;
using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Domain.Constants;
using eShopMonolith.Web.Extensions;
using eShopMonolith.Web.Mcp.OAuth;
using eShopMonolith.Web.Models.OAuth;
using eShopMonolith.Web.Options;
using eShopMonolith.Web.Security;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace eShopMonolith.Web.Controllers;

/// <summary>
/// The OAuth authorization endpoint of the MCP endpoint (Phase 22). OpenIddict has already checked the request – a
/// known client, its registered redirect URI, PKCE, allowed scopes and resource – and passes it here for the decisions
/// only the shop can make:
/// <list type="number">
/// <item>Is somebody signed in? If not: the normal sign-in (password and code) and back here.</item>
/// <item>Is it the admin, signed in <b>with the second factor</b>? A token can never be more than the session that
/// approved it.</item>
/// <item>The consent page: which app, where the answer goes, read only or also changes. On "Allow", the connection is
/// recorded ("Connected apps") and OpenIddict sends the code to the app.</item>
/// </list>
/// </summary>
public sealed class AuthorizationController(IMcpConnections connections, IOptions<ShopOptions> shopOptions) : Controller
{
    public const string Approve = "approve";

    /// <summary>The consent form's own fields; everything else is the authorization request, posted back unchanged.</summary>
    private static readonly HashSet<string> OwnFields = ["decision", "allowChanges", "__RequestVerificationToken"];

    [HttpGet("~" + McpOAuthExtensions.AuthorizePath)]
    [HttpPost("~" + McpOAuthExtensions.AuthorizePath)]
    public async Task<IActionResult> Authorize(string? decision, bool allowChanges, CancellationToken cancellationToken)
    {
        // Null when the MCP endpoint (and so the authorization server) is switched off.
        var request = HttpContext.GetOpenIddictServerRequest();
        if (request is null)
            return NotFound();

        var session = await HttpContext.AuthenticateAsync(IdentityConstants.ApplicationScheme);
        if (!session.Succeeded)
        {
            // The normal sign-in page, then back to exactly this request.
            return Challenge(
                new AuthenticationProperties
                {
                    RedirectUri = Request.PathBase + Request.Path + QueryString.Create(Parameters(request).Select(p => new KeyValuePair<string, string?>(p.Key, p.Value))),
                },
                IdentityConstants.ApplicationScheme);
        }

        var user = session.Principal;
        if (!user.IsInRole(Roles.Admin))
            return Refuse(Errors.AccessDenied, "Only the shop's admin can connect apps to the admin tools.");
        if (!user.SignedInWithSecondFactor())
            return RedirectToAction("Index", "TwoFactor", new { area = "Admin" });

        if (!string.Equals(decision, Approve, StringComparison.Ordinal))
        {
            if (HttpMethods.IsPost(Request.Method))
                return Refuse(Errors.AccessDenied, "The admin did not allow the connection.");

            // "Allow" posts to us, and we answer with a redirect to the app – which the browser checks against this
            // page's form-action as well (Phase 24). The redirect URI is a registered one: OpenIddict checked it before
            // this action ran.
            HttpContext.AllowFormTarget(new Uri(request.RedirectUri!));
            return View("Consent", new ConsentViewModel
            {
                ClientName = await connections.GetClientNameAsync(request.ClientId!, cancellationToken) ?? request.ClientId!,
                RedirectHost = new Uri(request.RedirectUri!).Host,
                AsksForChanges = request.HasScope(McpAccess.WriteScope),
                RequestParameters = Parameters(request),
            });
        }

        // Reading is what a connection is for; changes only when asked for and allowed; a refresh token when asked for.
        List<string> scopes = [McpAccess.ReadScope];
        if (allowChanges && request.HasScope(McpAccess.WriteScope))
            scopes.Add(McpAccess.WriteScope);
        if (request.HasScope(Scopes.OfflineAccess))
            scopes.Add(Scopes.OfflineAccess);

        var userId = user.GetUserId()!;
        // Recorded as a connection and as a security event of the audit trail.
        var connectionId = await connections.ApproveAsync(userId, request.ClientId!, scopes, cancellationToken);

        // What the tokens carry: who, which rights, for which resource (RFC 8707: the audience), under which connection
        // (so revoking it ends them). Only the access token needs them; there is no identity token (no OpenID Connect).
        var identity = new ClaimsIdentity(
            authenticationType: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme, nameType: Claims.Name, roleType: Claims.Role);
        identity.SetClaim(Claims.Subject, userId);
        identity.SetScopes(scopes);
        identity.SetResources(McpOAuthExtensions.ResourceFor(shopOptions.Value.PublicBaseUrl!).AbsoluteUri);
        identity.SetAuthorizationId(connectionId);
        identity.SetDestinations(_ => [Destinations.AccessToken]);

        return SignIn(new ClaimsPrincipal(identity), OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    /// <summary>An OAuth error back to the app (e.g. <c>access_denied</c>): it shows the user why, nothing is issued.</summary>
    private ForbidResult Refuse(string error, string description) =>
        Forbid(
            new AuthenticationProperties(new Dictionary<string, string?>
            {
                [OpenIddictServerAspNetCoreConstants.Properties.Error] = error,
                [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] = description,
            }),
            OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);

    /// <summary>
    /// The authorization request's parameters as text (without the consent form's own fields). Every parameter of an
    /// authorization request is a single string (the scopes are one space-separated value).
    /// </summary>
    private static List<KeyValuePair<string, string>> Parameters(OpenIddictRequest request) =>
        [.. request.GetParameters()
            .Where(p => !OwnFields.Contains(p.Key))
            .Select(p => new KeyValuePair<string, string>(p.Key, p.Value.ToString() ?? string.Empty))];
}
