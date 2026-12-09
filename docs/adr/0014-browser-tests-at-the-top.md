# 0014 – A few browser tests (Playwright) at the top of the test pyramid

**Status:** Accepted, Phase 30.

## Context
The integration tests talk to the app with `HttpClient` over the in-memory `TestServer`. They never run JavaScript, never
apply the Content Security Policy, never ask for gzip and never click. Phase 24's bug (Chrome blocked "Allow" on the
OAuth consent page because of `form-action`) passed all of them and was found by hand. The admin scripts had no test.

## Decision
- A fifth test project, `tests/eShopMonolith.E2ETests`: **Playwright** for .NET with **Chromium**, headless.
- The same test host as the integration tests (moved to the class library `tests/eShopMonolith.TestSupport`), started on
  **Kestrel** (.NET 10's `WebApplicationFactory.UseKestrel`) over **HTTPS** with a certificate made in memory.
- **Few tests**, one per path where browser, JavaScript, CSP and server meet: buying, the admin's 2FA with a remembered
  browser, the OAuth consent, the admin's form scripts.
- Every test fails on **any console or script error** – a CSP violation is a console error.
- Selectors by **role and label**; a missing label is fixed in the markup, not worked around in the test.
- `claude.ai` does not resolve in the test browser: no test can reach the real Claude.
- A failed test leaves a Playwright **trace**; the pipeline uploads it.

## Consequences
- The first run found two bugs the other tests could not see: in the test host, gzip copies of CSS and JS were served
  empty (fixed with `UseStaticWebAssets()`); and the discount form's "Type" had no label.
- The Build stage takes about 2–3 minutes longer (browser install, a second app start). No Azure cost.
- The first local run downloads Chromium (~150 MB, once).

## Alternatives
- **Selenium** – older, no auto-waiting, no trace viewer; more flaky tests for the same coverage.
- **More HTTP tests** – they cannot see JavaScript or the CSP, which was the gap.
- **All browsers** (Firefox, WebKit) – triple the time for a CSP and JS smoke check; Chromium is what found the bug.
- **Running against the deployed app** – needs a running environment and real accounts; tests would wake the database.

## Links
[`30-e2e-browser-tests.md`](../prompts/30-e2e-browser-tests.md), [`testing.md`](../testing.md) "How the browser tests
work", [`24-consent-form-action-csp.md`](../prompts/24-consent-form-action-csp.md).
