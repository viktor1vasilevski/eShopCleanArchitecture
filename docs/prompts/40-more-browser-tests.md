# Phase 40 – More browser tests

## Goal
Five browser tests cover these paths:
- a new customer confirms the address and buys;
- the admin signs in with a code, and a remembered browser skips it;
- the product form with an image, and the discount form;
- the dashboard tooltip;
- the MCP consent.

Three things run **only in a browser**, and no test covers them today. The integration tests post forms straight to the
server, so they would not notice if any of them broke:

| What | Where | If it broke |
|---|---|---|
| `site.js` asks before a destructive form is sent (`data-confirm`) | 8 forms, e.g. cancel an order, delete a review, block a customer, reset the authenticator | The action happens **without the question**. The form still works, so nobody notices. |
| Client-side validation (jQuery Validation + unobtrusive) | 18 forms, e.g. register, log in, checkout, the admin product form | The form still works through the server. Users wait for a round trip, and nobody notices. |
| Bootstrap's script for the phone menu | shop: navbar `collapse`; admin: sidebar `offcanvas` | On a phone the menu does not open, and it is the only navigation there. |

Any of these can break through a wrong script path, the CSP, or the way static files are served. The browser tests
already found one such bug: the gzip-compressed files ([`testing.md`](../testing.md)).

After this phase each of the three has one browser test. The rule in [`testing.md`](../testing.md) still holds: a
browser test is for a path where the browser, JavaScript, the CSP and the server meet.

## Learning focus
- **What only a browser test can prove.** An `HttpClient` test proves the server. A browser test proves that the page
  *as delivered* behaves: its scripts load under the CSP and run before anything reaches the server.
- **Playwright techniques that the current tests do not show yet:**
  - **dialogs:** `page.Dialog`, accept versus dismiss;
  - **"no request was sent":** listen to `page.Request` and count the posts;
  - **viewport:** the browser context at phone size.
- **Arrange through the fast path, act through the browser.** The customer and the order are made over HTTP (helpers
  in `TestSupport`). Only the step under test goes through the browser, so each test stays short and fast.

## Decisions
| # | Decision | Why |
|---|---|---|
| D1 | Three new tests (below), not one per form. | The script is shared: if `data-confirm` works on one form, it works on all eight. Per-form tests would be slow and add nothing. |
| D2 | **T1 – confirm dialog**: a customer with a placed order (made over HTTP) signs in in the browser and opens the order. "Cancel order": the dialog says "Cancel this order?". Dismiss: the order is still placed. Accept: the order is cancelled. | It is the customer's most important destructive action, and it shows both answers to the dialog. |
| D3 | **T2 – client-side validation**: on the register page, an empty display name and two different passwords. The messages appear next to the fields, and **no POST** reaches `/Account/Register`. Then the corrected form registers. | It proves the check happens in the browser, before the server, and that the form still goes through once it is valid. |
| D4 | **T3 – phone menu**: a viewport of 390 × 844. Shop: the menu is closed, "Toggle navigation" opens it, and a link in it works. Admin: "Open menu" opens the sidebar, and a link in it works. | Both Bootstrap components that need JavaScript, in one test. |
| D5 | `ShopInBrowser.RunAsync` gets an optional `viewport` parameter. The default stays as it is. | T3 needs it. The other tests do not change. |
| D6 | Out of scope: automatic accessibility checks (axe-core). | They need a new package, and their findings would be fixes to the views: a phase of its own, if wanted. |

## Build
- **Tests** (`tests/eShopMonolith.E2ETests`)
  - `ShopInBrowser.RunAsync(test, viewport?, name)`.
  - `CustomerTests`: T1, T2.
  - A new `LayoutTests` with T3.
  - `BrowserSignIn`: signing in through the form, shared by all browser test classes (it replaces three copies).
- **Test support**: `EShopWebApplicationFactory.NetworkClient`. With Kestrel, the factory's own clients go to port 443
  and do not trust the run's certificate. The browser tests set it to an `HttpClient` for the run's port that trusts
  only that certificate, so the HTTP helpers work there too.
- **No production code changes.** If a test finds a bug, it is fixed in this phase and named in the Status.
- **Docs**
  - [`testing.md`](../testing.md): the browser tests table (what each one proves) and the three techniques.
  - [`study-guide.md`](../study-guide.md): a pointer to the new tests where the CSP and scripts are explained.
  - `OVERVIEW.md` roadmap.

## Cost
The browser tests take about 15 s now. Three more add roughly 10 s. The pipeline step stays the same.

## Status
- [x] Plan approved (2026-12-21)
- [x] Built and tested: build 0 warnings; Architecture 32, Domain 113, Application 334, Integration 270, browser 8
  (3 new). Integration and browser tests ran twice, all green; the browser tests take about 18 s. Each new test failed
  once with its script switched off (`site.js`, the validation scripts, the navbar toggle). No production code changed.
  Found while writing: leaving a field shows its message and moves the button, so a click right after can miss it.
  The tests send the form with Enter instead (written down in `testing.md`).
- [x] Docs updated: `testing.md` (what each browser test proves, the techniques, `NetworkClient`), `study-guide.md`,
  `OVERVIEW.md`
- [ ] Checked by the owner
