# 0012 – A remote MCP server inside the web app, OAuth only, admin with 2FA

**Status:** Accepted, Phase 11 (API key); OAuth in Phase 22; OAuth only in Phase 25.

## Context
The owner wants to manage the shop by talking to the Claude app ("put 10% on all soaps"). That needs a remote MCP
server that Claude can reach over HTTPS, with access no weaker than the admin pages.

## Decision
- The MCP server is **part of the web app** (`/mcp`, Streamable HTTP, stateless), not a separate service. Its tools
  call the **same Application services and validators** as the admin controllers – a second user interface.
- **Off unless switched on** (`Mcp:Enabled`).
- **OAuth 2.1 is the only way in**: the shop is its own authorization server (OpenIddict, stores in `AppDbContext`),
  two pre-registered public clients (`claude-ai`, `claude-code`), PKCE, scopes `mcp:read` / `mcp:write`, short access
  tokens, rolling refresh tokens, audience = the `/mcp` URL.
- Consent requires an admin **signed in with the second factor**; every call re-checks admin, lockout and 2FA.
- No delete tools, no blocking, no images; write tools are marked destructive and the docs say "ask every time"
  (customer texts reach the model – prompt injection).

## Consequences
- One deployment, one database, one audit trail (channel `Mcp`); revocation is a row in the same database.
- The API key of Phase 11 – an admin login without a second factor that never expired – is gone.
- The OAuth server is now attack surface of the shop (see the consent GET finding in plan 26, follow-up work).
- Adding a tool is a small, tested change ([`mcp-server.md`](../mcp-server.md) §6).

## Alternatives
- **A local (stdio) MCP server** – works only on the owner's machine, needs database access from there.
- **API key** (Phase 11) – simple; no second factor, no expiry, no read-only option.
- **External identity provider (Entra ID)** – a second user store for one admin.

## Links
[`mcp-server.md`](../mcp-server.md), [`11-mcp.md`](../prompts/11-mcp.md), [`22-mcp-oauth.md`](../prompts/22-mcp-oauth.md),
[`25-mcp-oauth-only.md`](../prompts/25-mcp-oauth-only.md).
