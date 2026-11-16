# Phase 24 – The OAuth consent page may send its answer to the registered app

Read [`docs/OVERVIEW.md`](../OVERVIEW.md) and [`22-mcp-oauth.md`](22-mcp-oauth.md) first.

## Goal
**"Allow" on the consent page must work in a real browser.** On the first OAuth connection from claude.ai
(2026-11-16), Chrome blocked it:
`Sending form data to '…/connect/authorize' violates the following Content Security Policy directive: "form-action 'self'"`.

What happens:
1. The consent form posts to the shop (`/connect/authorize`), which `form-action 'self'` allows.
2. The shop answers with a redirect to the app's registered redirect URI (`https://claude.ai/api/mcp/auth_callback?code=…`).
3. Browsers apply `form-action` to every redirect that follows a form submission, too. claude.ai is not `'self'`, so
   the code never reaches Claude.

The integration tests did not catch it: the test client follows no CSP. Since the API key is no longer configured in
claude.ai, MCP from claude.ai works again only after this fix.

## Learning focus
CSP covers the whole navigation a form starts, redirects included. Widen a policy for one response and one
validated origin only, never globally.

## Decisions
| # | Question | Proposal | Why |
|---|---|---|---|
| L1 | Where the policy is widened | Only on the response that **renders the consent page**: `form-action 'self' <origin of the request's redirect_uri>`. Every other page keeps `form-action 'self'`. | `form-action` is enforced from the policy of the page that holds the form. One page, one origin. |
| L2 | Is the origin safe to add | Yes. It comes from `redirect_uri`, which OpenIddict has already checked against the client's **registered** URIs before the request reaches `AuthorizationController` (an unregistered one never gets the page). Only the scheme, host and port are added, never a path. | Nothing a visitor types can widen the policy. |
| L3 | How a controller tells the security-headers middleware | A small helper `SecurityHeaders.AllowFormTarget(HttpContext, Uri)` stores the origin in `HttpContext.Items`. The middleware (which sets the header at `OnStarting`, last) reads it and builds `form-action 'self' <origin>`. | The middleware runs first and writes the header last: a controller cannot simply overwrite it. One explicit, named door. |

## Build
1. **Web**:
   - `SecurityHeaders`: `AllowFormTarget(HttpContext, Uri)` and the middleware reading it;
   - `AuthorizationController`: call it before showing the consent view.
2. **Docs**:
   - `architecture.md` (CSP: the one exception and why);
   - README (MCP, if a word on browsers is needed);
   - this file's Status.

## Tests
Integration:
- the consent page's CSP has `form-action 'self' https://claude.ai`, and nothing else is widened;
- the Claude Code client's consent page has `http://localhost:33418`;
- a normal page (home, admin) keeps `form-action 'self'`;
- the existing OAuth flow tests stay green.

Then a real check: connect claude.ai again (by the owner) and confirm through *Connected apps* and the logs.

## Costs
None.

## Out of scope
Removing the API key (next phase, now that OAuth can actually be used from claude.ai).

## Status
Approved 2026-11-16 (L1–L3 as proposed). Built on branch `fix/consent-form-action-csp`, not committed yet.

- **Done**:
  - Web:
    - `SecurityHeaders.AllowFormTarget(HttpContext, Uri)` (absolute http(s) only, origin only), and the middleware
      widens `form-action` only for a response that asked for it;
    - `AuthorizationController` calls it right before rendering the consent page.
  - Docs: `architecture.md` (the one CSP exception).
- **Tests**: `McpOAuthTests.The_consent_page_lets_its_form_lead_to_the_registered_app_and_nowhere_else` (claude.ai and
  Claude Code). The consent page's CSP is exactly the normal one plus the origin, and the home page of the same
  session keeps the strict one.
- **Results**:
  - Release build with 0 warnings;
  - Architecture 26, Domain 108 and Application 238 green;
  - integration 209 (207 + 2 new) green, **twice**;
  - **red first**: without the controller's call the new tests fail exactly at the missing origin.
- **Still to do after the deploy**: the owner connects claude.ai again; check *Connected apps* and the logs
  (`/connect/token`).
