# Phase 22 – OAuth 2.1 for the MCP endpoint

Read [`docs/OVERVIEW.md`](../OVERVIEW.md), [`11-mcp.md`](11-mcp.md), [`16-admin-2fa.md`](16-admin-2fa.md) and the
analysis (finding S1) first. Third step of the roadmap (20 → 21 → **22 OAuth for MCP** → 23 Azure operations →
24 caching).

## Goal
Today `/mcp` is opened by **one long-lived API key**:
- it is the admin, with no second factor;
- it never expires;
- it cannot be limited to reading.

After this phase Claude connects the way the MCP specification describes:
- it asks the shop for permission;
- the owner signs in **with the password and the code from the phone** and approves;
- Claude gets a **short-lived token** for exactly this server, with exactly the rights that were approved.

Nothing to copy, nothing that leaks and stays valid forever.

## Learning focus
OAuth 2.1 from the inside, on both sides at once:
- the **authorization server**: authorization code + PKCE, the consent page, short-lived access tokens and rotating
  refresh tokens;
- the **resource server**: protected resource metadata (RFC 9728), audience-bound tokens (RFC 8707), scopes per tool.

Plus how a remote MCP client finds all of it on its own (`401` → metadata → sign-in).

## What the client expects (checked 2026-11-15)
Sources:
- the MCP authorization specification (2025-11-25: RFC 9728 required for servers, PKCE S256 required, three ways to
  register a client: a Client ID Metadata Document (CIMD), a pre-registered client, or DCR);
- Claude's connector documentation ("Authentication for connectors").

What Claude does and needs:
- **Discovery**:
  - an unauthenticated call gets `401` with `WWW-Authenticate: Bearer resource_metadata="…"`;
  - the metadata's `resource` must equal the server URL **exactly as entered in Claude** (`https://<app>/mcp`);
  - Claude uses only the **first** authorization server listed.
- **Authorization server**: metadata at `/.well-known/oauth-authorization-server` (or OIDC discovery);
  `code_challenge_methods_supported: ["S256"]`; endpoints answer within 10 s; the token endpoint accepts
  `application/x-www-form-urlencoded`; errors use RFC 6749 codes (`invalid_grant`).
- **Redirect URIs**:
  - `https://claude.ai/api/mcp/auth_callback` for claude.ai, Desktop and mobile;
  - Claude Code uses a loopback redirect on **any port** (`http://localhost:<port>/callback`,
    `http://127.0.0.1:<port>/callback`).
- **Refresh**: Claude refreshes up to 5 minutes before expiry and on a `401`. Refresh tokens of public clients must
  **rotate**. Claude asks for `offline_access` when it is listed.
- **Registration**: a custom connector can use a **client ID typed in "Advanced settings"** (the secret is optional,
  so a public client is fine), CIMD (only if the authorization server advertises `client_id_metadata_document_supported`
  and auth method `none`), or DCR (a `registration_endpoint`).

## Decisions
| # | Question | Proposal | Why |
|---|---|---|---|
| K1 | Who issues the tokens | **The shop itself**, with [OpenIddict](https://documentation.openiddict.com/) (an open-source OAuth 2.1 / OpenID Connect server library for ASP.NET Core). Its stores are 4 tables in the same `AppDbContext`, added by one migration. The user signs in with the **existing** Identity login, including 2FA. | The point is a token that only exists after the admin's password **and** code; Identity already knows both. An external provider (Entra ID) would not know the shop's admin or its 2FA, and does not support Claude's registration methods without extra setup. |
| K2 | How Claude registers as a client | **Owner's choice, see the questions below.** Proposal: **two pre-registered public clients**, made by the seeding:<br>• `claude-ai` with the redirect `https://claude.ai/api/mcp/auth_callback`;<br>• `claude-code` with loopback redirects, port ignored.<br>You type `claude-ai` once in the connector's "Advanced settings". No open registration endpoint. | It is the most closed variant: only these two clients exist, nobody can register a third. CIMD would be more automatic, but the shop would have to download and trust a document from a URL the client chooses (SSRF protection, an allow-list). DCR lets anyone register clients – exactly the open door this phase closes. |
| K3 | Who may approve | Only an **admin** signed in **with the second factor** (the same rule as `AdminControllerBase`: `amr = mfa` or a remembered device). The consent page names the client and the **redirect host** (`claude.ai`, as the specification requires) and the rights. | The token can never be more than the session that approved it. |
| K4 | Rights (scopes) | Two scopes:<br>• `mcp:read` – the `ReadOnly` tools (lists, `Get…`);<br>• `mcp:write` – everything else.<br>On the consent page "Allow changes" is a checkbox, ticked by default. A write tool without `mcp:write` is a clear tool error. Plus `offline_access` for the refresh token. | Exactly what finding S1 asked for: read-only access is now possible and visible. The tools are already marked `ReadOnly` (the tool annotations). |
| K5 | Tokens | **Access token 15 minutes** in ASP.NET Core Data Protection format (opaque to Claude, validated by the app itself). Audience = the MCP resource URL (RFC 8707: a token for another server does not work here). **Refresh token 14 days, rotating**, with the reuse of an old one detected. Every call still checks that the user is an admin with 2FA (`AdminLookup`, as today). | One app is both server and resource, so it needs no signing certificate in Key Vault (no cost, nothing to renew). Data Protection keys already exist; Phase 23 moves them to Blob Storage + Key Vault, which then protects the tokens too. Taking the admin role away, or turning 2FA off, still closes the endpoint with the next call. |
| K6 | Revoking | On the admin page "Two-factor sign-in": **"Connected apps"** with a **"Revoke"** button, which revokes the authorization and all its tokens. "Forget remembered devices" and a password change revoke them too. | You see what is connected and can cut it off without a deploy. |
| K7 | Old tokens in the database | Old and revoked tokens and authorizations are deleted by OpenIddict's pruning, as a **sweep task** of the background work (Phase 18). | Reuse: it runs only while the database is awake anyway. No Quartz package. |
| K8 | The API key | **Owner's choice, see the questions below.** Proposal: **two steps**. This phase adds OAuth **next to** the key (the key keeps working, unchanged). Once you have connected Claude with OAuth in Azure, a small follow-up phase removes the key with all its code, settings and docs. | If anything about OAuth does not work in Azure on the first try, Claude still works over the key while it is fixed. |

## Build
1. **Packages** (central, locked):
   - `OpenIddict.AspNetCore` and `OpenIddict.EntityFrameworkCore`, the latest stable version that supports .NET 10
     (checked when building);
   - no other package.
2. **Infrastructure**:
   - the OpenIddict stores in `AppDbContext` (migration **`AddOpenIddict`** – 4 tables, which only add);
   - seeding of the two clients and the scopes (`IdentitySeeder` → its own idempotent step);
   - `ISweepTask` for pruning;
   - token lifetimes and rotation;
   - the Data Protection token format.
3. **Web**:
   - `Mcp/OAuth/`: the authorize endpoint (sign-in check, consent page, issuing the code) and the token endpoint
     (through OpenIddict);
   - the `/mcp` authentication with the SDK's `McpAuthenticationHandler` (protected resource metadata, the `401`
     challenge) plus OpenIddict validation;
   - a scope check per tool (`mcp:write` for every tool that is not `ReadOnly`);
   - "Connected apps" with "Revoke";
   - the consent view (no inline script or style – the CSP stays as it is);
   - loopback redirect matching that ignores the port, for `claude-code` only.
4. **Infra**: none. **Pipeline**: none. **Costs**: none.
5. **Docs**: README (how to connect Claude: URL + client ID `claude-ai`), `architecture.md` (an OAuth section),
   `azure-setup.md`, `OVERVIEW.md`, Status.

## Tests
- **Integration**, with a real OAuth flow through `HttpClient`:
  - discovery: `401` + `resource_metadata`, the metadata documents, `resource` exact;
  - authorize: refused without sign-in or without 2FA; the consent page shows host and rights;
  - a code + PKCE give a token, and a wrong `code_verifier` does not;
  - with the token, a read tool works;
  - `mcp:read` only: a write tool is a tool error;
  - a refresh rotates, and the old refresh token is dead;
  - revoke: the next call is `401`;
  - the admin's 2FA off: `401`;
  - an expired token: `401`;
  - a redirect URI that is not registered is refused;
  - the loopback port is ignored for `claude-code` only;
  - the API key still works (K8, step 1).
- **Architecture**: the agreed tool list is unchanged, and every tool has `ReadOnly` set explicitly (the scope depends
  on it).
- **By hand, after the deploy**: connect Claude in "Advanced settings" with the client ID `claude-ai`, approve, call a
  read tool and a write tool.

**To prove, not assume:**
- that claude.ai accepts a client ID without a secret for a custom connector (the documentation says the secret is
  optional);
- that the SDK's `McpAuthenticationHandler` and OpenIddict validation work together on `/mcp`;
- that OpenIddict's current version runs on .NET 10 without warnings.

If one of these fails, the plan comes back to the owner before anything is built around it.

## Out of scope
Removing the API key (the follow-up phase, K8). CIMD and DCR. OpenID Connect (`id_token`, user info) – Claude does
not need them. Tokens for customers.

## Status
Approved 2026-11-15 with the recommended choices: K2 (a) two pre-registered public clients; K8 (a) the API key stays
next to OAuth until OAuth is proven in Azure. **In progress** on branch `feature/mcp-oauth`, not committed.

**Done (code builds with 0 warnings; the last full integration run before the docs: 189 old + 13 new, all green):**
- Packages: OpenIddict 7.9.0 (`OpenIddict.EntityFrameworkCore` in Infrastructure, `OpenIddict.AspNetCore` in Web). All
  Microsoft 10.0.14 packages raised to **10.0.15**, because OpenIddict's EF package needs EF Core Relational ≥ 10.0.15;
  `dotnet-ef` in `dotnet-tools.json` raised to 10.0.15 as well.
- Infrastructure:
  - `builder.UseOpenIddict()` in `AppDbContext`, and the migration **`AddOpenIddict`** (4 tables, only creates);
  - `OAuthOptions` (the resource);
  - `Seed/OAuthClientSeeder`, called by `DatabaseInitializerExtensions.SeedAsync`, which the start-up and
    `IdentitySeedingTask` use;
  - `Seed/OAuthPruningTask` (a sweep task, daily);
  - `Identity/OAuthGrants`, which revokes everything on a password change, a password reset, "forget devices" and an
    authenticator reset;
  - `Identity/McpConnections` (`IMcpConnections`: approve, list, revoke, with audit events);
  - `AdminLookup.IsActiveAdminAsync`.
- Application:
  - `Constants/McpAccess` (scopes, client ids, redirect URIs);
  - `IMcpConnections`, `ConnectedAppResponse`, `IAdminLookup.IsActiveAdminAsync`;
  - `AuditAction.McpAppConnected` (19) and `McpAppRevoked` (20), with their Activity texts;
  - `AccountErrors.ConnectionNotFound`.
- Web:
  - `Mcp/OAuth/McpOAuthExtensions`:
    - the OpenIddict server and validation;
    - `/connect/authorize` (passthrough) and `/connect/token`;
    - discovery at `.well-known/oauth-authorization-server` and `.well-known/openid-configuration`;
    - PKCE required; resources registered;
    - tokens in the Data Protection format; access token 15 min, refresh token 14 days, rolling;
    - **refresh token reuse leeway 30 s, set explicitly** (Claude retries a lost refresh answer with the old token);
    - validation with the audience plus authorization and token entry validation;
    - the SDK's `AddMcp` (protected resource metadata).
  - `Mcp/OAuth/McpOAuthAuthenticationHandler` (checks the token, then `IsActiveAdminAsync`, then builds the same
    principal as the key, plus scope claims).
  - `AddShopMcp(configuration, environment)`: the policy uses both schemes. The API key's challenge is a bare 401; the
    `WWW-Authenticate` header comes from the MCP scheme.
  - The `RequireWriteScope` tool filter, with `ToolResults.MissingScope` (error code `Mcp.ScopeMissing`).
  - `Controllers/AuthorizationController` and `Views/Authorization/Consent.cshtml`.
  - `Areas/Admin/ConnectedAppsController` and its view, plus a link on `TwoFactor/Manage`.
  - `ClaimsPrincipalExtensions.SignedInWithSecondFactor` (`AdminControllerBase` uses it too).
- Tests: `McpOAuthTests` (13):
  - discovery;
  - the flow with read and write; read-only refused with `Mcp.ScopeMissing`;
  - not signed in → login; a customer → `access_denied`;
  - a wrong PKCE verifier; a redirect or resource that is not registered;
  - a refresh rotates, and a retry within the leeway works; after the leeway a reuse revokes the whole chain (a host
    with the leeway set to 0);
  - revoke through the admin page → 401; 2FA off → 401;
  - the key still works.

  The rule "every tool says ReadOnly or Destructive" was already enforced by `McpConventionTests`.

**Changes against the plan**: `claude-code` has a **fixed port** (`--callback-port 33418`, exact redirect URIs)
instead of matching loopback redirects with the port ignored – simpler, and with no custom redirect validation. Audit
events for connecting and disconnecting were added.

**Session 2026-11-15 (2):** `restore --locked-mode` OK; Release rebuild (`--no-incremental`) 0 warnings; Domain 108,
Application 238, Architecture 26 tests green. README's MCP section updated (OAuth as the recommended way, Claude
Code `--client-id claude-code --callback-port 33418`, claude.ai "Advanced settings" → `claude-ai`, Connected apps;
the key kept as the alternative).

**Still to do (next session):**
1. The integration tests: run 1 of this session green (202/202); **one more run** is needed.
2. Docs:
   - `architecture.md`: an OAuth section (both sides, tokens, scopes, revoking, the leeway);
   - `azure-setup.md`: nothing new in Azure; how to check the connection after the deploy;
   - `OVERVIEW.md`: phase 22.
3. A summary for the owner, and what to prove by hand after the deploy: connect claude.ai with `claude-ai`, approve,
   call a read tool and a write tool, then see the app under "Connected apps" and disconnect it.
4. Afterwards (K8, step 2, a separate small phase): remove the API key.
