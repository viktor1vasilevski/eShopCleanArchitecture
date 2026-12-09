# Phase 30 – End-to-end tests in a real browser (Playwright)

Read [`docs/testing.md`](../testing.md), [`24-consent-form-action-csp.md`](24-consent-form-action-csp.md) and
`tests/eShopMonolith.IntegrationTests/Infrastructure` first.

## Goal
**A few tests that use the shop the way a person does: in a real browser, with real JavaScript and the real Content
Security Policy.**

The integration tests talk to the app over `HttpClient`. They see HTML, status codes and headers, but they never run
JavaScript, never apply the CSP and never click a button. Phase 24 showed the cost of that: Chrome blocked "Allow" on
the OAuth consent page (`form-action`), all 208 tests were green, and the owner found the bug by hand. The two admin
scripts (`product-image.js`, `discount-form.js`) and `site.js` have no tests at all.

## Learning focus
**The top of the test pyramid.** It holds a few slow tests that prove the parts *together*: browser, HTML, JS, CSP,
cookies and server. They are not more tests of the rules, which stay in the fast layers. Also:
- selectors by **role and label** (`GetByRole`, `GetByLabel`) instead of CSS classes, so a test reads like what a
  user sees, and a page without proper labels shows up as hard to test;
- **auto-waiting** instead of `sleep`, the main defence against flaky browser tests;
- a **trace** (screenshots, DOM, network) kept for a failed test, so a red pipeline can be understood without running
  it again.

## Today's state (2026-12-09)
- 4 test projects: Architecture, Domain, Application, Integration (`WebApplicationFactory` with the in-memory
  `TestServer`, SQL Server and Azurite in Testcontainers). xUnit 2.9.3.
- The shared test host (`EShopWebApplicationFactory`, `TestCustomer`, `Totp`, `CapturingEmailSender`, `McpOAuthFlow`,
  …) lives inside the integration test project.
- The pipeline runs the unit tests, then the integration tests, in the Build stage on a Microsoft-hosted Linux agent
  with Docker.

## Decisions
| # | Question | Proposal | Why |
|---|---|---|---|
| E1 | Where | A new project `tests/eShopMonolith.E2ETests`. The shared host and helpers move to a small class library `tests/eShopMonolith.TestSupport`, used by both test projects. | Browser tests are slow and need a browser installed; their own project keeps `dotnet test` of the integration tests unchanged. A shared library is cleaner than one test project referencing another. |
| E2 | How the browser reaches the app | The same factory, started on **real Kestrel** on a free port of `localhost`, over **HTTPS** with a certificate the test creates in memory (the browser is told to accept it). Same SQL Server and Azurite containers. | `TestServer` has no network port, so a browser cannot reach it. HTTPS as in production: secure cookies, HSTS and the CSP behave as they do for real users. `WebApplicationFactory` in .NET 10 can start Kestrel (checked first when building; fallback: start the app host ourselves). |
| E3 | Browser | **Chromium**, headless. | The Phase 24 bug was in Chrome; one engine is enough for a CSP and JS smoke check. |
| E4 | Which flows | Four tests: **(1)** a customer registers, opens the confirmation link from the captured e-mail, adds a product and checks out, and sees the order number; **(2)** the admin signs in with the 2FA code and "remember this device", and the second sign-in skips the code; **(3)** OAuth consent: "Allow" takes the browser to the registered app with a code (the Phase 24 regression; the navigation to claude.ai is intercepted, nothing leaves the machine); **(4)** the admin creates a product with an image and a discount (the two admin scripts). | The paths where JS, CSP, cookies and redirects meet. The rules behind them are already tested below. |
| E5 | CSP and console | Every test fails on **any CSP violation or console error**, on every page it opened (one shared listener). | That catches the whole class of bugs, not only the one consent page. |
| E6 | Selectors | Role and label only. If a page has no proper label, **fix the markup** (`<label for>`, `aria-label`), not the test. | Readable tests and a small accessibility gain. |
| E7 | Evidence of a failure | A Playwright trace for a **failed** test only, published as a pipeline artifact. | You can open it in the trace viewer and step through the failure. |
| E8 | Package | Plain `Microsoft.Playwright` with our own xUnit fixture (one browser per run, a new context per test). | Explicit and readable; no base class that hides the setup. |
| E9 | Pipeline | Build stage, after the integration tests: install Chromium (`playwright.ps1 install --with-deps chromium`), run, publish results and traces. About +2–3 minutes, **no Azure cost**. | Every PR is checked in a browser before anything is deployed. |

## Build
1. **TestSupport**: move the shared host and helpers out of `IntegrationTests/Infrastructure` (namespaces adjusted);
   the integration tests stay green, unchanged otherwise.
2. **E2ETests**: the fixture (Kestrel + HTTPS + Playwright browser), the CSP/console listener, trace on failure, the
   four tests.
3. **Markup fixes** that the selectors uncover (labels), if any.
4. **Pipeline**: the E2E step + artifacts. `dotnet-tools.json` / lock files as needed.
5. **Docs**: `testing.md` (the new layer, how to install the browser once locally, how to open a trace), README
   commands, `CLAUDE.md` commands, `architecture.md` if needed, `OVERVIEW.md` roadmap, this file's Status.

## Tests
This phase *is* tests. Red check by hand: put Phase 24's bug back (the narrow `form-action`) and see test (3) fail.
Then break `discount-form.js` and see test (4) fail. All five test projects green; the E2E and integration tests
twice.

## Not in this phase
- Other browsers (Firefox, WebKit) and mobile sizes.
- Screenshot comparison (visual regression).
- An automatic accessibility audit (axe-core), a good follow-up once the tests select by role and label.

## Status
Approved 2026-12-09 with the proposed choices E1–E9. Built on branch `test/e2e-playwright`, not committed yet.
- `WebApplicationFactory.UseKestrel` (.NET 10) worked as planned; no fallback needed.
- **Found by the first run** (both fixed):
  - in the test host, a browser got **empty CSS and JS**: the `.gz` copies of a build live under `obj/`, and only
    Development maps them. Fixed with `UseStaticWebAssets()` in `EShopWebApplicationFactory`. Production is not
    affected (a publish puts the `.gz` files in `wwwroot`). The integration tests never noticed: `HttpClient` does not
    ask for gzip;
  - the discount form's **"Type" had no label** (a custom `id` broke `<label for>`); the select keeps its `asp-for` id now
    and `discount-form.js` uses it.
- `Page.RouteAsync` does **not** see a navigation that follows a redirect: the first run of the consent test reached
  the real claude.ai with a (useless) code. Now `claude.ai` does not resolve in the test browser
  (`--host-resolver-rules`), and the test waits for the browser's *request* to the callback instead of the page.
- The E2E project references `Microsoft.AspNetCore.Mvc.Testing` directly (its build targets do not flow through
  TestSupport).
- Red checks by hand: with Phase 24's narrow `form-action`, the consent test fails with Chrome's CSP error in the
  message; with `discount-form.js` looking for the old id, the discount test fails.
- Tests: Architecture 29, Domain 110, Application 298, Integration 210, Browser 4 (integration and browser green twice).
