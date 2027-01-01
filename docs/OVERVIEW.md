# eShopMonolith – Project Overview

> Living document. Nothing here is set in stone – update it as the project evolves.
>
> To learn from the code, read this page, then follow the tours in [`study-guide.md`](study-guide.md).

## Why this project exists
A learning project and a **comparison** with its sibling [eShopAzure](../../eShopAzure), a *modular* monolith.
eShopMonolith builds the **same shop** as a **plain monolith**: same features, same layers, same rich domain
models – but one database context, navigations between entities and one transaction per use case.
Building both makes the trade-offs between the two styles concrete.

## What we are building
An ASP.NET Core MVC web shop (.NET 10) with two sides:
- **Admin** (`Areas/Admin`, role `Admin`) – manages categories, products (with images), discounts, reviews,
  orders and customers.
- **Customer** (default area, role `Customer`) – browses products, writes reviews and buys (pays on delivery, or online with PayPal or a card, both in PayPal's sandbox),
  and gets an e-mail when an order is placed, shipped or cancelled.

Since Phase 11 the admin side has a second entrance: a **remote MCP server** (`/mcp`) lets the owner manage the shop
by talking to the Claude app. It is another user interface on the same use cases, not a second application.

## Architecture in one paragraph
**Clean Architecture** (Domain → Application → Infrastructure → Web, dependencies point inwards) with
**DDD tactical patterns without aggregates**: rich entities (private setters, factories, intent-named methods,
invariants inside the entity), value objects and domain exceptions – but no aggregate boundaries. Entities
reference each other with **navigation properties**, there is **one `AppDbContext`**, and a use case saves
everything it changed in **one `SaveChanges`** (one transaction). Details: [`architecture.md`](architecture.md)
(written in Phase 1); the key decisions one by one: [`adr/`](adr/).

## Decisions taken before Phase 1 (2026-11-09)
| # | Topic | Decision | Why |
|---|---|---|---|
| 1 | Data access | **No EF Core or Dapper in Application.** A generic `IRepository<T>` (CRUD + reads projected with a `selector`, which need no `Include`) registered as an open generic. A **specific** repository (`IOrderRepository : IRepository<Order>`) only where an entity must be loaded with its children (`Include`/`ThenInclude`) or needs a special query – expected for `Order`, `Basket`, `Product`. `IUnitOfWork` = the `AppDbContext`. | Strict Clean Architecture: Application stays testable with fakes; `Include` lives in Infrastructure. Little code for the simple entities. |
| 2 | Application layer | Plain **services** per area (`CheckoutService`, `ProductService`…). No CQRS/MediatR, no vertical slices. | Directly comparable with eShopAzure; the only difference is the monolith style. |
| 3 | Features | Same as eShopAzure. Order e-mails: **outbox + `BackgroundService` in the web app** that sends the e-mail directly (no Service Bus, no Functions). Images: **Blob Storage** (Azurite locally). | The outbox keeps "order saved but e-mail lost" impossible without a distributed system. Blob Storage keeps the app cloud-ready. |
| 4 | Azure | **Local first** (local SQL Server, Azurite, User Secrets, Testcontainers); Azure later as its own phase. Code is cloud-ready from the start (options classes, `DefaultAzureCredential`, no files on disk). | Focus on code and architecture; Azure was already learned in eShopAzure. |
| 5 | Where | `D:\repos\eShopMonolith` (sibling: `D:\repos\eShopAzure`), new repo in Azure DevOps org `viktorvasilevski2`, project `E`. *Since Phase 38 the code is on GitHub; the pipeline stayed in Azure DevOps.* | Same place and way of working as eShopAzure. |
| 6 | Reuse | **Domain, Application, Infrastructure from scratch.** Views, CSS, layout and the admin menu copied from eShopAzure and adapted. Small helpers (`Result`/`Error`, `DomainException`, rate limiting, health checks, test factory) taken over as ideas. | The logic is the point of the project; the look is not. |

## Plain vs modular – what will differ from eShopAzure
| | eShopAzure (modular) | eShopMonolith (plain) |
|---|---|---|
| Database contexts | 4 (`identity`, `catalog`, `reviews`, `ordering` schemas) | **1** `AppDbContext` |
| References between areas | ids only, no cross-module foreign keys | **navigations and foreign keys** (`OrderLine.Product`, `Review.Customer`) |
| Reading another area | through contracts (`ICatalogProductLookup`) | **directly** (navigation / projection) |
| Checkout | reserve stock → save order → compensate on failure | **one transaction** (stock, order, basket) |
| Order e-mails | outbox → Service Bus → Azure Function | outbox → `BackgroundService` → e-mail |
| Migrations | one set per context | one set |

## Roadmap (same order as eShopAzure)
1. **Admin login locally** – solution skeleton, `AppDbContext` with Identity, seeded admin, protected Admin area.
2. Catalog – categories and products CRUD (admin), browsing (customer).
3. Product images – Blob Storage (Azurite).
4. Reviews – customer registration, reviews and ratings, admin moderation.
5. Basket and orders – checkout (pay on delivery), order statuses, admin orders and customers.
6. Discounts – percentage or fixed amount, product or category, date range, best one wins, frozen in orders.
7. Order e-mails – outbox + background sender.
8. Azure – App Service, Azure SQL, Blob Storage, Key Vault via Bicep and the pipeline.

**Production-grade phases** (after the feature roadmap; goal: textbook quality and understanding the *why*):

9. Global exception handling, architecture tests, observability (OpenTelemetry → Application Insights).
10. Security headers + CSP, central package management + analyzers. (The audit trail, Part C, was postponed – done in
    Phase 15.)
11. Remote MCP server – the admin use cases as tools for the Claude app (`/mcp`, off unless configured; the API key
    of this phase was replaced by OAuth in Phases 22 and 25).
12. Fixes from an independent review – PR validation, SQL-ordered ids, outbox claim and retention, web hardening, database checks, clean-up ([`12-review-fixes.md`](prompts/12-review-fixes.md)).
13. Fixes from a second review – paging overflow, deterministic stock conflict test, outbox sends inside their lease,
    at most 3 orders waiting to be shipped per customer, current SDK in CI, docs ([`13-second-review-fixes.md`](prompts/13-second-review-fixes.md)).
14. Password reset and e-mail confirmation – links by e-mail through the outbox, the token made at send time and never
    stored; a confirmed address before the first order ([`14-password-reset-email-confirmation.md`](prompts/14-password-reset-email-confirmation.md)).
15. Audit trail – who changed what, when and through which door (browser, Claude, background), in the same transaction;
    values only for non-personal fields; admin page "Activity" ([`15-audit-trail.md`](prompts/15-audit-trail.md)).
16. Two-factor sign-in for the admin – required for the admin area and for `/mcp`; authenticator app (TOTP), QR code
    drawn on the server, recovery codes ([`16-admin-2fa.md`](prompts/16-admin-2fa.md)).
17. "Remember this device" for the admin's two-factor sign-in – a browser that entered the code may skip it for 30
    days; "Forget remembered devices" ([`17-admin-2fa-remember-device.md`](prompts/17-admin-2fa-remember-device.md)).
18. Let the serverless database sleep – no outbox polling (a signal on commit), no database work at start-up,
    housekeeping only while the database is awake anyway, no deploy for docs-only pushes (auto-pause was 15 min;
    since 2026-11-23 it is Azure's default 60 min, required by `AutoPause` at the free limit)
    ([`18-database-idle-cost.md`](prompts/18-database-idle-cost.md)).
19. A key for the readiness probe (new per deployment, never stored; without it 404 and no database call) and Bicep
    build + lint in the Build stage ([`19-readiness-key-bicep-check.md`](prompts/19-readiness-key-bicep-check.md)).
20. Consistency gaps closed – category concurrency token (+ MCP `GetCategory`), login timing, owner check in the cancel
    query, `FirstOrDefaultAsync` for single reads, a smoke test of `/` and `/mcp`
    ([`20-consistency-gaps.md`](prompts/20-consistency-gaps.md)).
21. Account rules in Application – the former 519-line `AccountService` split into `IAccountService` (Application, the
    rules), `ICredentialService` and `ITwoFactorService` (Infrastructure, pure Identity); Identity behind the port
    `IIdentityAccounts`; `IUnitOfWork.ExecuteInTransactionAsync`
    ([`21-account-rules-to-application.md`](prompts/21-account-rules-to-application.md)).
22. OAuth 2.1 for the MCP endpoint – OpenIddict, consent with the second factor, PKCE, scopes read/write, rotating
    refresh tokens, *Connected apps* ([`22-mcp-oauth.md`](prompts/22-mcp-oauth.md)).
23. Back-off for a background round that keeps failing – 1 min doubling up to 1 h, reset on success, one Error at the
    cap; a lasting fault no longer keeps the database awake
    ([`23-background-failure-backoff.md`](prompts/23-background-failure-backoff.md)).
24. The OAuth consent page may send its answer to the registered app – `form-action` widened by one validated origin,
    on that page only; Chrome had blocked "Allow" ([`24-consent-form-action-csp.md`](prompts/24-consent-form-action-csp.md)).
25. MCP through OAuth only – the API key removed (`Mcp:Enabled` switches it on), OpenIddict logs at *Warning* (no codes
    or tokens in the logs), one connection per app ([`25-mcp-oauth-only.md`](prompts/25-mcp-oauth-only.md)).
26. Documentation – checked against the code, one source per fact, decisions as ADRs (`adr/`), new `mcp-server.md`,
    `deployment.md` (incl. rollback), `configuration.md`, `troubleshooting.md`, a PR template, a branch for every
    change ([`26-documentation.md`](prompts/26-documentation.md)).
27. Unit tests for the five application services that only the integration tests covered (basket, orders, admin
    orders, discounts, review moderation) ([`27-application-service-tests.md`](prompts/27-application-service-tests.md)).
28. Study guide – eleven tours through the code in reading order, each with a tried exercise; a test keeps every path
    named in the docs alive ([`28-study-guide.md`](prompts/28-study-guide.md)).
29. A short row lock for every stock change – checkout and cancel lock their products until the commit, so a second
    buyer or an admin's rename waits instead of failing the checkout; "out of stock" instead of "try again"
    ([`29-stock-row-locks.md`](prompts/29-stock-row-locks.md), [ADR 0013](adr/0013-short-row-locks-for-stock-changes.md)).
30. Browser tests – Playwright and Chromium against the app on Kestrel over HTTPS: buying, the admin's 2FA with a
    remembered browser, the OAuth consent (Phase 24's bug as a test), the admin's form scripts; any console or CSP error
    fails a test ([`30-e2e-browser-tests.md`](prompts/30-e2e-browser-tests.md), [ADR 0014](adr/0014-browser-tests-at-the-top.md)).
31. Code coverage as a report – all five test projects into one report, in the pipeline's Code Coverage tab and
    locally with `scripts/coverage.ps1`; no threshold ([`31-code-coverage.md`](prompts/31-code-coverage.md)).
32. Closing the coverage gaps – 17 integration tests for the admin and shop actions and MCP tools no test ran (editing,
    switching and deleting discounts, the basket's quantity and remove, cancelling an order, deleting categories and
    reviews, customers and reviews through MCP); each one seen failing first ([`32-coverage-gaps.md`](prompts/32-coverage-gaps.md)).
33. Product pictures through MCP – `SetProductImage` (the server downloads a keyword URL from an allowed host and keeps
    its own copy) and `RemoveProductImage`, both with the concurrency token; `imageUrl` in the product results; every
    redirect checked against the allowlist ([`33-mcp-product-images.md`](prompts/33-mcp-product-images.md),
    [ADR 0015](adr/0015-downloads-only-from-allowed-hosts.md)).
34. Fewer, better comments – a written rule (why, not what; no history in code; long explanations in `docs/` with a
    pointer) and the code cut to it: about a third of the comment lines in `src` went, no code changed
    ([`34-comment-diet.md`](prompts/34-comment-diet.md), [rule](ways-of-working.md#comments-in-code)).
35. One Save for a product and its image – the image field is on the product form; a chosen file is staged at once
    (`temp/`), so a form error does not lose it, and Save stores the data and the image together under the row version;
    a storage lifecycle rule deletes unsaved files ([`35-product-form-single-save.md`](prompts/35-product-form-single-save.md),
    [ADR 0016](adr/0016-staged-image-uploads.md)).
36. Product and category forms that use the width – details on the left, image and visibility on the right; one column
    on a phone ([`36-admin-form-layout.md`](prompts/36-admin-form-layout.md)).
37. Charts on the admin dashboard – sales of the last 30 days, orders by status, stock and ratings, as SVG drawn on the
    server, without a chart library ([`37-dashboard-charts.md`](prompts/37-dashboard-charts.md)).
38. The code on GitHub – the repository moved from Azure Repos with its whole history; the same pipeline stays in Azure
    DevOps and reads GitHub ([`38-github-source.md`](prompts/38-github-source.md)).
39. Validation inside the use cases – the service checks its own request first and returns a `ValidationError`;
    controllers and MCP tools no longer validate, so a new entrance cannot forget it; guarded by architecture tests
    and the compiler ([`39-validation-in-use-cases.md`](prompts/39-validation-in-use-cases.md),
    [ADR 0006](adr/0006-result-validation-domain-exceptions.md)).
40. More browser tests – the confirm dialog before a destructive form, client-side validation that sends nothing,
    and the menus on a phone: what only a browser runs, so HTTP tests cannot see it break
    ([`40-more-browser-tests.md`](prompts/40-more-browser-tests.md)).
41. Search by meaning – "something warm for winter" finds the wool jacket: product vectors from Azure OpenAI in a
    `vector` column of the same database, made in the background; name matches first; without the model the search is
    by name, as before ([`41-semantic-search.md`](prompts/41-semantic-search.md),
    [ADR 0017](adr/0017-search-by-meaning-in-the-database.md)).
42. Shopping assistant – a side panel where a signed-in customer describes what they want and a chat model
    (`gpt-6-luna`) suggests products, found with the shop's own read-only tools and shown as cards from the database;
    20 messages a day, no stored conversations ([`42-shopping-assistant.md`](prompts/42-shopping-assistant.md),
    [ADR 0018](adr/0018-shopping-assistant.md)).
43. An e-mail when the shop fails – one alert rule in Azure, once a day, only for failures that need a person
    ([`43-error-alert.md`](prompts/43-error-alert.md)).
44. When something fails half-way – a commit without an answer, a second step that fails, a change Identity refuses, a
    message that cannot be saved: no wrong state and no wrong message ([`44-failure-paths.md`](prompts/44-failure-paths.md)).
45. A rate limit on the search – 30 a minute per visitor, so one script cannot use up the shared capacity of the paid
    model; browsing stays free ([`45-search-rate-limit.md`](prompts/45-search-rate-limit.md)).
46. Add stock – "20 arrived" is added to whatever is there, from a page of its own or by telling Claude; a sale
    meanwhile is no conflict ([`46-add-stock.md`](prompts/46-add-stock.md)).
47. Pay online with PayPal – sandbox only, behind a port for other providers: order first, payment second; the server asks
    PayPal, the browser proves nothing; an unpaid order is cancelled after an hour, a cancelled one refunded; the shop
    sells in US dollars ([`47-paypal-payment.md`](prompts/47-paypal-payment.md),
    [ADR 0019](adr/0019-online-payment-behind-a-port.md)).
48. PayPal in Azure – the sandbox keys come from Key Vault, and PayPal tells the shop about a payment when the customer never
    comes back; the message is checked, and only names the payment ([`48-paypal-in-azure.md`](prompts/48-paypal-in-azure.md)).
49. Two fixes from a code review – a recovery code no longer passes the lockout, and a payment of the wrong amount is saved
    for a person to solve instead of being found again every round
    ([`49-lockout-and-wrong-amount.md`](prompts/49-lockout-and-wrong-amount.md)).
50. Dependabot – once a month a pull request with newer packages, which a person finishes and merges; the lock file of the
    deployment's script is checked before the merge ([`50-dependabot.md`](prompts/50-dependabot.md)).
51. Pay by card – PayPal's card fields on a page of their own; the bank confirms the customer (3-D Secure), and our server charges
    only when that worked; a declined card can be followed by another, at most five; the shop never sees the number
    ([`51-card-payments.md`](prompts/51-card-payments.md), [ADR 0020](adr/0020-card-fields-of-the-provider.md)).
52. A page for the end of the free month – while Azure pauses the database, visitors read why the shop is closed and when it opens
    again; no error page needs the database any more ([`52-database-pause-page.md`](prompts/52-database-pause-page.md)).
53. A start of the app leaves the database asleep – App Service's own request at a start read the home page and used more than a
    third of December's free time; two app settings stop it
    ([`53-warm-up-wakes-database.md`](prompts/53-warm-up-wakes-database.md)).

## Ground rules (same as eShopAzure)
- No secrets, passwords or personal data in the repo – ever. No default/fallback passwords.
- Registration can never create an admin.
- All timestamps in UTC. Enums never use `0` as a meaningful value.
- Result pattern for expected failures, FluentValidation for input.
- async/await everywhere, always propagate `CancellationToken`.
- Thin controllers – logic lives in the Application layer, rules in the Domain.
- One phase at a time; each phase starts with a plan in `docs/prompts/` and code comes only after approval.
