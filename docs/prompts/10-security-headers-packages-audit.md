# Phase 10 – Security headers, central package management + analyzers, audit trail

Read [`docs/OVERVIEW.md`](../OVERVIEW.md) first. Phases 1–9 are done. Goal as in Phase 9: production-grade, textbook
quality – and the *why* of every piece. Three independent parts, built and handed over **in this order**:

| Part | What | Needs Azure | Migration |
|---|---|---|---|
| **A** | Security headers + Content Security Policy | no | no |
| **B** | Central Package Management, lock files, .NET analyzers | no | no |
| **C** | Audit trail (who changed what, when) – and an honest look at soft delete | no | yes |

---

## Part A – Security headers and Content Security Policy (CSP)

### Why
The server already protects itself (anti-forgery, rate limiting, HTTPS/HSTS). Security **headers** tell the
**browser** how to protect the user, for attacks the server cannot see:
- **XSS** – if an attacker ever gets HTML into a page (a review text rendered unencoded by a future bug), a CSP that
  allows only scripts **from our own files** makes the injected `<script>` or `onclick=` simply not run.
  CSP is the second line of defence behind Razor's HTML encoding.
- **Clickjacking** – our admin page inside an invisible `<iframe>` on another site, tricking a click on "Delete".
  `frame-ancestors 'none'` forbids framing.
- **MIME sniffing, referrer leaks, unused browser features** – one header each.

### Today's state (measured)
- No external resources at all (Bootstrap and jQuery are served from `wwwroot/lib`) – a strict `'self'` policy fits.
- What a strict CSP would block: **2 inline `<script>` blocks** (`_DiscountFormScript.cshtml`, product `Edit.cshtml`),
  **7 `onsubmit="return confirm(...)"` handlers** and **5 `style="..."` attributes**.

### Decisions (to approve)
| # | Question | Proposal | Why |
|---|---|---|---|
| A1 | Headers | Middleware `SecurityHeadersMiddleware` (Web) on every response: `Content-Security-Policy`, `X-Content-Type-Options: nosniff`, `Referrer-Policy: strict-origin-when-cross-origin`, `X-Frame-Options: DENY` (for old browsers; CSP `frame-ancestors` is the modern one), `Permissions-Policy: camera=(), microphone=(), geolocation=(), payment=()`, `Cross-Origin-Opener-Policy: same-origin`. Kestrel's `Server` header off. | A few lines, no package: the headers are plain strings, and writing them ourselves shows exactly what each does. (Libraries such as NetEscapades.AspNetCore.SecurityHeaders exist – worth it when policies vary per page.) |
| A2 | The policy | `default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; font-src 'self'; connect-src 'self'; form-action 'self'; frame-ancestors 'none'; base-uri 'self'; object-src 'none'`. `data:` for images only (Bootstrap's built-in SVG icons in CSS). **No `'unsafe-inline'`, no nonces.** | The strictest policy the app can run with. `'unsafe-inline'` would switch off the XSS protection – the main reason for CSP. |
| A3 | Inline code | Move the 2 inline scripts to `wwwroot/js/*.js`; replace the 7 `onsubmit=` with `data-confirm="..."` + one small handler in `site.js`/`admin.js`; replace the 5 `style=` with CSS classes. | External files are allowed by `'self'`; nonces would also work, but every view would have to carry one – files are simpler and cache better. |
| A4 | Keeping it so | **Architecture test** that scans all `.cshtml`: no `<script>` without `src`, no `on…=` attributes, no `style=` – fails the build if someone adds one. **Integration tests**: the headers on a page, the policy contains no `unsafe-inline`. | The policy breaks silently in the browser (blocked script, no server error) – the test makes it break loudly in CI instead. |
| A5 | Violation reports | **Not now** (recommended). A `report-uri` endpoint is an unauthenticated POST that anyone can call; it needs its own rate limit and size limit. Revisit when there are real users. | Small app, every page covered by the test of A4 – the reports would add attack surface for little information. |
| A6 | HSTS | Unchanged (already on outside Development; App Service is HTTPS-only). | – |

### Build
1. `Web/Security/SecurityHeadersMiddleware` + `UseSecurityHeaders()`; Kestrel `AddServerHeader = false`.
2. Views: scripts to files, `data-confirm`, CSS classes. Check every page that used them (admin products/discounts/orders/
   customers/reviews, customer orders/reviews/profile).
3. Tests: architecture (Razor scan), integration (headers present on a shop page, an admin page and the error page;
   no `unsafe-inline`; pages still render).
4. **Visual check** (by the owner, or by me in a throw-away container if you allow): the confirm dialogs and the
   discount form script still work – the one thing tests cannot see (JavaScript in a browser).

---

## Part B – Central Package Management, lock files, analyzers

### Why
- **One version per package**, in one file. Today `xunit`, `Microsoft.NET.Test.Sdk`, `coverlet` and
  `xunit.runner.visualstudio` are each listed 4×, `Azure.Identity` 2× – updating means finding every copy, and two
  projects can silently drift apart. **Central Package Management** (CPM, `Directory.Packages.props`) is NuGet's
  built-in answer: `PackageVersion` once, `PackageReference` without a version in the projects.
- **Reproducible builds**: without a lock file, a transitive dependency can change between two builds of the same
  commit. `packages.lock.json` + `--locked-mode` in CI means "the pipeline builds exactly what you built".
- **Analyzers**: the compiler checks syntax and types; the .NET analyzers check *quality* (culture-dependent
  formatting, wrong `IDisposable` use, performance traps). With `TreatWarningsAsErrors` they become rules.

### Today's state (measured with `AnalysisLevel=latest-recommended`, without changing files)
268 warnings: **250 × CA1707** (underscores in names – the test method naming convention `Checkout_adds_…`, normal
for tests) and **18 real ones**: CA1861 ×5 (constant arrays as arguments), CA1716 ×4 (names that are keywords in
other .NET languages), CA1822 ×3 (could be static), CA1001 ×2 (owns a disposable field, not disposable), CA1711,
CA1848, CA1305, CA1859 ×1. No `.editorconfig` yet.

### Decisions (to approve)
| # | Question | Proposal | Why |
|---|---|---|---|
| B1 | CPM | `Directory.Packages.props` with `ManagePackageVersionsCentrally`, every version there, grouped (runtime, Azure, OpenTelemetry, tests) with a comment why a version differs where it does. | NuGet's standard since 6.2; one place to update. |
| B2 | Transitive pinning | **Off** (default). | Pinning every transitive package is for when a vulnerable transitive version must be forced; NuGet Audit (B4) tells us when. |
| B3 | Lock files | `RestorePackagesWithLockFile=true` (all projects) + the pipeline restores with `--locked-mode`. | The pipeline fails if the packages differ from the committed lock file instead of quietly building something else. |
| B4 | NuGet Audit | `NuGetAuditMode=all` (also transitive packages), level `low`. Warnings are errors, so a known vulnerability fails the build. | Since .NET 8 restore checks the GitHub advisory database; `all` also catches vulnerable transitive packages. |
| B5 | Analyzers | `AnalysisLevel=latest-recommended` in `Directory.Build.props`. Fix the 18 findings (or, where a rule does not fit, disable it in `.editorconfig` **with a comment why**). CA1707 off for test projects only. | "recommended" is Microsoft's curated set; `all` is very noisy. Every exception documented. |
| B6 | Code style | `.editorconfig` with the conventions the code already follows (file-scoped namespaces, `var`, braces, naming) + `EnforceCodeStyleInBuild=true` for a **small** set of rules as warnings. | Style in review comments wastes time; the build can do it. Start small – only rules the code already meets. |

### Build
1. `Directory.Packages.props`; remove `Version=` from all `.csproj`; lock files; pipeline `--locked-mode`.
2. `Directory.Build.props`: `AnalysisLevel`, `NuGetAuditMode`, `EnforceCodeStyleInBuild`; `.editorconfig`.
3. Fix the findings; document every disabled rule.
4. README: how to add or update a package (one place, then `dotnet restore --force-evaluate` to refresh the lock files).

---

## Part C – Audit trail (and why not soft delete)

### Why
"Who changed the price of this product, and when?", "Who cancelled this order – the customer or an admin?",
"Who deleted that category?" Today the app knows **when** a row last changed (`UpdatedAtUtc`) but not **who**, and a
deleted row leaves no trace. A production system with an admin needs **accountability**.

### Soft delete – honest assessment
Soft delete (`IsDeleted` + a global query filter instead of `DELETE`) is often presented as best practice, but it is
mainly a way to answer "what was deleted" – and it costs a lot:
- every **unique index** must exclude deleted rows (a deleted category "Lamps" blocks a new "Lamps");
- **foreign keys** no longer protect anything (a "deleted" category still has products);
- every query, report and `Include` must remember the filter (or the global filter hides rows you *do* need);
- it conflicts with **GDPR**: account deletion must really delete (decided in Phase 4/5).
In this app the cases where "deleted" should stay visible are **already domain concepts**: a product is *hidden*
(`IsActive`), a review is *rejected*, an order is *cancelled*. What is missing is not "keep the row", it is
**"record who did it"** – that is an **audit trail**, which also covers deletes.

### Decisions (to approve)
| # | Question | Proposal | Why |
|---|---|---|---|
| C1 | Soft delete | **No soft delete** (recommended), for the reasons above. Alternative if you still want it: only for `Category` and `Discount`, with filtered unique indexes – I would then explain each cost in the code. **Your decision.** | The audit trail answers "who deleted what" without the costs. |
| C2 | Audit trail | Table `AuditEntries`: id, UTC time, user id (or `system` for background work), action (`Added` / `Modified` / `Deleted`), entity type, entity id, **names** of the changed properties, trace id. Written by an EF `SaveChangesInterceptor` in the **same transaction** as the change. | Same idea as the outbox: change and its record together or not at all. The trace id links the entry to the request in Application Insights. |
| C3 | Values? | **Property names only, no old/new values.** | Values would copy personal data (names, addresses, review texts) into a second table that account deletion must also clean. Names answer "who changed the price"; the value history can be added later for chosen non-personal fields (e.g. price). |
| C4 | Which entities | All `Entity` types **except** `OutboxMessage` and `Basket`/`BasketItem` (technical / high churn, low value). | Otherwise every e-mail sent and every "add to basket" would be an audit row. |
| C5 | Who | `ICurrentUser` (Application interface; Web implementation from `HttpContext.User`, `null` outside a request → `system`). | Application and Infrastructure stay free of ASP.NET Core; the architecture tests keep it so. |
| C6 | Account deletion | Audit entries of the deleted user keep the row but the **user id is set to `NULL`** in the same transaction (like orders, Phase 5). | Accountability for the change stays ("an account that no longer exists did this"), the personal link goes. |
| C7 | Showing it | **Admin page "Activity"** (paged, newest first, filter by entity type) + on product/order/category detail pages a small "History" box. *Optional* – if you prefer, only the table now and the pages later. | Data nobody can see is not used. |
| C8 | Identity | Changes in Identity (block/unblock, password) are **not** in the trail now (`AppUser` is not an `Entity`). Out of scope, noted. | Identity has its own security stamp/lockout data; a separate topic. |

### Build
1. Domain: `AuditEntry` (not an `Entity` subclass – it is not audited itself), enum `AuditAction`.
2. Application: `ICurrentUser`; read side `IAuditQueryService` for the admin page (if C7).
3. Infrastructure: `AuditTrailInterceptor` (separate from the timestamp `AuditInterceptor`), configuration (index on
   entity type + id, on time), migration `AddAuditTrail`, anonymisation in account deletion.
4. Web: `HttpCurrentUser`; admin "Activity" page and history boxes (if C7).
5. Tests: integration (a price change creates one `Modified` entry with `Price` and the admin's id; a delete creates
   `Deleted`; background outbox sends create none; account deletion nulls the user id; a failed save writes no
   audit entry); architecture (Application has no `HttpContext`).

---

## Out of scope
CSP violation reporting (A5), transitive pinning (B2), soft delete (C1, unless you decide otherwise), value history
(C3), Identity changes in the audit trail (C8), domain events, alerts, resilience (later phases).

## Done when
- A: every response carries the headers; no inline script/handler/style left and a test keeps it so; the confirm
  dialogs and the discount form work in a browser.
- B: one `Directory.Packages.props`; lock files used in CI; analyzers on; 0 warnings with every exception documented.
- C: every change to an audited entity has an entry with user, action, properties and trace id, in the same
  transaction; account deletion anonymises; (C7) the admin can read it.
- 0 warnings; all test projects green (integration twice); pipeline green; docs and this Status updated.

## Status
- 2026-11-10: plan written, **waiting for approval** (decisions A1–A6, B1–B6, C1–C8; C1 and C7 need your choice).
- 2026-11-10: **A and B approved** by the owner. **C postponed** (decisions C1/C7 open) – to a later phase.
- 2026-11-10: **Part A code done.** `Web/Security/SecurityHeaders` (first middleware, `OnStarting`), Kestrel without
  `Server` header; 2 inline scripts → `wwwroot/js/admin/discount-form.js`, `product-image.js`; 7 `onsubmit` →
  `data-confirm` + `wwwroot/js/site.js` (both layouts); 4 `style="max-width…"` → `shop-narrow`/`shop-medium`;
  stars → `css/stars.css` (also removed the duplicated star CSS from `site.css` and `admin.css`).
  Tests: `RazorContentSecurityPolicyTests` (architecture, 4) and `SecurityHeadersTests` (integration, 9).
- 2026-11-10: **Part B code done.** `Directory.Packages.props`, versions removed from all 7 projects;
  `packages.lock.json` per project, pipeline restore `--locked-mode`; NuGet Audit `all`/`low`; `AnalysisLevel
  latest-recommended`, `EnforceCodeStyleInBuild`, `.editorconfig`. Findings: 3 fixed in code, the rest either
  generated code (migrations) or switched off with a reason (see below).
- 2026-11-10: Build 0 warnings; Architecture 19, Domain 99, Application 84, integration 100 tests green
  (integration twice). **Not verified in a browser**: the confirm dialogs, the discount form, the image preview and the
  stars (JavaScript/CSS – the owner checks, list in the hand-over).

- 2026-11-10: **Bug reported by the owner** while checking in the browser: "Add to basket" for a discounted product
  failed with *"This item was changed by someone else…"*. Reproduced with an integration test: the discount was a
  coincidence – **any second, different product added to an existing basket** failed (since Phase 5). Cause: ids are
  made by the domain, but EF's default for a Guid key is "generated on add", so the new `BasketItem` found through
  `basket.Items` was taken for an existing row → `UPDATE` of 0 rows → `DbUpdateConcurrencyException`. Fix:
  `Entity.Id` is `ValueGeneratedNever` for all entities (`AppDbContext`); migration `DomainGeneratedIds` (no SQL, model
  snapshot only). Regression test `A_second_product_can_be_added_to_an_existing_basket_and_bought` – fails without
  the fix, passes with it. Every earlier test used one product per basket. Integration 101 tests green (twice).
- 2026-11-10: a "dark frame" shop look was tried at the owner's request and **reverted** by the owner (not committed).
- 2026-11-10: runs **#280** and **#281** failed at "Grant the app identity access to the database" (the file-based
  script under CPM, then its machine-specific lock file – both rows below); the app was not deployed by them, Azure
  kept running `e449240`. Pushed as `4f9ce8a`: run **#282 green** (locked restore, all tests, Bicep, migrations
  incl. the empty `DomainGeneratedIds`, SQL access, deploy, smoke test). Checked on the deployed app: `/`, a static
  file, the 404 page and the login page all carry CSP, `nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy`,
  `Permissions-Policy`, `Cross-Origin-Opener-Policy` and no `Server` header; the home page has no inline script or
  style. **Parts A and B done.** Part C (audit) postponed.

### Differences from the plan
| What | Why |
|---|---|
| Bug fix outside the plan: `Entity.Id` `ValueGeneratedNever` + migration `DomainGeneratedIds` | See the Status entry above – found by the owner's browser check, the reason a manual check is part of "done". |
| A2: `img-src` also allows **`blob:`** | The product image preview (before upload) uses `URL.createObjectURL`; without `blob:` the preview would silently stay empty. Found while moving the script. |
| A2: in **Development** `connect-src` also allows `ws://localhost:*` / `wss://localhost:*` | The SDK's hot-reload script talks over a local WebSocket on another port. Production keeps `'self'`. |
| A3: stars use **21 classes** (`stars-0 … stars-100`, 5 % steps) instead of the inline `--stars-fill` | A per-value style attribute cannot move to a file. One star is 20 %, a 5 % step is invisible. The star CSS (duplicated in `site.css` and `admin.css`) moved to one `stars.css`. |
| A4: the Razor scan found a **comment** in `_Stars.cshtml` quoting the old attribute | Rewritten; the scan is line-based and deliberately strict. |
| B1: `System.Security.Cryptography.Pkcs` stays a direct reference | It pins a patched version of a transitive dependency (SqlClient brings a vulnerable one); commented in `Directory.Packages.props`. |
| B3: **`src/Directory.Build.props`** declares `RuntimeIdentifiers=linux-x64` | The pipeline's migration bundle is restored for linux-x64; without the runtime in the lock files that restore did not match them (verified: `--locked-mode -r linux-x64` failed) and CI would have rewritten the lock files for exactly that build. Now both restores are locked. |
| B5: code fixes – `StockQuantity.ToString()` with `InvariantCulture` (CA1305), startup log via `[LoggerMessage]` (CA1848), two test classes dispose their meter factory (CA1001), a test helper returns `Task<bool>` (CA1859) | Real findings, small. CA1305 is a real bug class: the number format would depend on the server's culture. |
| B5: switched off with reason – CA1716 (VB keywords `Shared`, `Error`; C#-only solution), CA1707 in tests (test names are sentences); suppressed **locally** with justification – CA1822 on the test controller (MVC actions cannot be static), CA1711 on `WebAppCollection` (xUnit naming) | An exception is either global with a reason in `.editorconfig` or local with a `Justification` – never silent. |
| B5: migrations marked `generated_code = true` | Written by the EF tools; they produced IDE0161/CA1861 and would again with every new migration. |
| B: **`scripts/grant-sql-access.cs` under CPM** (after run #280 failed) | The pipeline's file-based script had `#:package Name@version`; under the new `Directory.Packages.props` that is error NU1008, so the deploy stopped at "Grant the app identity access to the database" (Build stage and Bicep/migrations were green; the app was not deployed). Missed because only `.csproj` files were checked – a file-based app is a project too. Fix: `Microsoft.Data.SqlClient` 6.1.7 (the version EF Core already brings) in `Directory.Packages.props`, versions removed from the script, own lock file `scripts/grant-sql-access.packages.lock.json`, `RestoreLockedMode=$(TF_BUILD)` so the pipeline's restore of the script is locked too (verified: a changed version fails with NU1004 as in CI, passes otherwise). The script runs with SQL admin rights, so it is also covered by NuGet Audit and the analyzers now (builds with 0 warnings). The app's lock files only reclassify SqlClient as `CentralTransitive` – same resolved versions. |
| B: the script's lock file must be **machine-independent** – `#:property PublishAot=false` (after run #281 failed) | File-based apps default to Native AOT, which adds `Microsoft.DotNet.ILCompiler` (same version as the SDK) and the current machine's runtime to the restore. The lock file made on Windows (`win-x64`, ILCompiler 10.0.14) never matched the Linux agent (`linux-x64`, 10.0.15) → NU1004 in locked mode. My "as in CI" check ran on the same Windows machine, so it could not see this. The script only runs with `dotnet run`, so AOT is off and the lock file holds only `net10.0`. Verified this time in a throw-away **Linux** .NET SDK container (repo mounted read-only, locked restore only, script not run). |
| B: a stale `obj/project.assets.json` kept reporting NU1015 after the first (broken) restore | The first `Directory.Packages.props` had `--` inside an XML comment (invalid XML). Fixed the comment; deleting `obj` of the project cleared the cached error. |
