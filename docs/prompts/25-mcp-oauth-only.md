# Phase 25 – MCP through OAuth only; no secrets in the logs; one connection per app

Read [`docs/OVERVIEW.md`](../OVERVIEW.md), [`22-mcp-oauth.md`](22-mcp-oauth.md), [`24-consent-form-action-csp.md`](24-consent-form-action-csp.md)
and the analysis [`docs/analysis/project-analysis-2026-11-15.md`](../analysis/project-analysis-2026-11-15.md) (S1, A3, C1) first.

## Goal
On 2026-11-16 claude.ai was connected through OAuth for the first time. The logs show `/connect/token` 200 and then
`/mcp` 200, and *Connected apps* lists it. Before that, every call had used the API key. Three things follow:

1. **The API key goes.** Nothing uses it any more. It is a full admin credential without a second factor, it never
   expires, and it cannot be limited to reading (S1). Today MCP exists only while the key is set (A3), and every OAuth
   call makes the key handler log a false "API key is invalid" warning (C1, seen 4 times for 4 calls).
2. **No secrets in the logs.** At Information level, OpenIddict logs the whole authorization request, including the
   anti-forgery token, and the response, including the **authorization code**. All of it lands in Application
   Insights. The code is short-lived, single-use and bound to PKCE, so the risk is small, but a secret does not belong
   in a log.
3. **One connection per app.** Every click on "Allow" creates a new permanent authorization, even when the app never
   redeems the code. That left 8 rows for one real connection on 2026-11-16.

## Learning focus
Retiring a credential safely: prove with data that nobody uses it (the logs), then remove it in code, and only then in
the vault. Logging hygiene for security libraries. OpenIddict's "reuse the permanent authorization" pattern.

## Decisions
| # | Question | Proposal | Why |
|---|---|---|---|
| N1 | What switches MCP on | A plain setting `Mcp:Enabled` (default `false`). Bicep sets `Mcp__Enabled=true` for dev, and `appsettings.Development.json` sets it locally. `Shop:PublicBaseUrl` stays required when it is on. | Explicit and versioned. It is not a secret, so it does not belong in Key Vault. Off by default, as before. |
| N2 | Leftover `Mcp:ApiKey` / `Mcp:AdminUserEmail` in Key Vault | Ignored by the code. One Warning at start-up, "Mcp:ApiKey is set but no longer used – delete the secret", without the value. The owner deletes both secrets after the deploy (command in `azure-setup.md`). | The deploy does not depend on the vault being cleaned first. The warning makes a forgotten secret visible. |
| N3 | A request that still sends the old key | 401 with the OAuth pointer, like any request without a valid token. No special handling or log. | It is just an invalid bearer token now. |
| N4 | OpenIddict's logs | `"OpenIddict": "Warning"` in `appsettings.json` (all environments). Errors and refused requests stay visible. | Its Information entries carry codes, tokens and form fields. |
| N5 | A second "Allow" for the same admin and app | Same rights as an existing valid connection → **reuse** that connection (no new row, no second audit event). Different rights (read-only before, changes now, or the other way round) → create the new one and revoke the older ones of that app. | One row per app in *Connected apps*. Failed attempts leave nothing behind. A change of rights is a real reconnection. |

## Build
1. **Web**:
   - `McpOptions`: `Enabled` only, with N2's warning;
   - `McpExtensions`: no key scheme, the policy names only the OAuth scheme;
   - delete `McpApiKeyAuthenticationHandler`;
   - move the `auth_method = mcp` claim constants to the OAuth handler;
   - `McpLog`: remove the key messages, add the N2 warning;
   - `appsettings.json` (N4), `appsettings.Development.json` (`Mcp:Enabled`).
2. **Application/Infrastructure**: `IAdminLookup.FindAdminUserIdAsync` removed (only the key used it);
   `McpConnections.ApproveAsync` follows N5.
3. **Infra**: app setting `Mcp__Enabled = 'true'`.
4. **Docs**:
   - README (MCP: OAuth only; Claude Code via `--client-id claude-code --callback-port 33418`);
   - `azure-setup.md` (switch MCP on/off with `Mcp__Enabled`; delete the two old secrets);
   - `architecture.md`, `OVERVIEW.md`, this file's Status.

## Tests
- The integration helper that gets a token (today in `McpOAuthTests`) moves to `Infrastructure/`. `McpTests` (21)
  use OAuth tokens instead of the key; the factory sets `Mcp:Enabled`.
- `Mcp:Enabled=false` → `/mcp` 404 (replaces "no key → 404" and "weak key → off").
- The old key as a bearer → 401 with the `WWW-Authenticate` pointer.
- An OAuth call writes **no** "invalid API key" entry, and the log of a whole flow contains neither the code nor the
  anti-forgery token (N4).
- N5:
  - "Allow" twice with the same rights → one connection;
  - read-only, then with changes → one connection with the new rights, and the old one's token is refused.
- Leftover key setting → one Warning at start-up, without the value (N2).

## Owner's steps after the deploy
1. Check that claude.ai still works (it uses OAuth).
2. Delete `Mcp--ApiKey` and `Mcp--AdminUserEmail` from Key Vault. Commands are in `azure-setup.md`.
3. Restart the app; the N2 warning is then gone.

## Costs
None.

## Out of scope
- The sweep window and connection pooling (D2).
- E-mail re-send (P1).
- Expand/contract rule (I1).

## Status
Approved 2026-11-16 (N1–N5 as proposed). Built on branch `fix/mcp-oauth-only` (`fix/`, not `refactor/`: it changes
behaviour), not committed yet.

- **Done**:
  - Web:
    - `McpOptions` is only `Enabled`, plus the name of the retired setting;
    - `McpApiKeyAuthenticationHandler` deleted;
    - the policy names only `McpOAuth`, whose handler now owns `auth_method = mcp`;
    - `McpLog`: the key messages are gone, `RetiredApiKeyStillSet` is new (N2, without the value);
    - `HttpCurrentUser` reads the claim from the OAuth handler;
    - `appsettings.json`: `"OpenIddict": "Warning"`; `appsettings.Development.json`: `Mcp:Enabled`.
  - Application/Infrastructure:
    - `IAdminLookup.FindAdminUserIdAsync` removed;
    - `McpConnections.ApproveAsync` reuses a connection with the same scopes and revokes, then replaces, one with
      other scopes (audit event `McpAppRevoked`).
  - Infra: app setting `Mcp__Enabled = 'true'`; the Key Vault comment updated.
  - Docs:
    - README (MCP: OAuth only, one browser, the current claude.ai steps, 17 tools);
    - `azure-setup.md` (switch, delete the two old secrets);
    - `architecture.md` (MCP section and a **new OAuth section**, which Phase 22 had not added);
    - `OVERVIEW.md` (also the missing line for Phase 22).
- **Tests**:
  - the OAuth helpers moved to `Infrastructure/McpOAuthFlow`;
  - `McpTests` get their tokens through the real flow;
  - replaced: the wrong key, key header and configured-admin tests → "a retired key or any unknown secret is a 401
    with the pointer", "a token does not open the admin pages", "switched off: no `/mcp`, no metadata, no
    `/connect/authorize`", "a leftover key is reported without its value";
  - new in `McpOAuthTests`: the same rights reuse the connection; other rights replace it and end the old token; a
    whole flow logs neither the code nor the tokens nor form fields, and nothing of OpenIddict below *Warning*;
  - **red first**: without the N5 logic and the log level, these 3 new tests fail.
- **Results**:
  - Release build with 0 warnings;
  - Architecture 26, Domain 108 and Application 238 green;
  - integration 208 green, **twice**.
- **Owner after the deploy**:
  - claude.ai still works;
  - delete `Mcp--ApiKey` and `Mcp--AdminUserEmail` (`azure-setup.md`) and restart.
