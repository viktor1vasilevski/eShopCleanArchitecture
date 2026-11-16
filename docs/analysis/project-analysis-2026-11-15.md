# eShopMonolith – project analysis (2026-11-15, second pass)

Read-only review of the whole repository at commit `c6a63af` (main), after Phases 18–22. Nothing was changed except
this file. It replaces the first analysis of the same day (commit `a73161f`); the section "Status of the first
analysis" below says which of its findings are now closed. Cost figures are estimates for the serverless free offer
with `BillOverUsage` (0.5 vCore minimum while awake ⇒ 1,800 vCore-s per awake hour, 100,000 vCore-s free per month).

## Executive summary

- **The code is in very good shape.** The layers are clean and enforced by tests, the entities are rich, and the account rules are now in Application (Phase 21).
- **Every use case saves once** (or runs in one explicit transaction), and five entities have `rowversion`. There are roughly 500 test cases.
- **The big cost problem from the first analysis is fixed.** The app no longer wakes the database by itself (Phase 18), the readiness probe has a key (Phase 19), and docs-only pushes do not deploy.
- **Remaining cost leaks are small but real.** Pooled SQL connections and the 5-minute sweep window keep the database awake a few minutes past each visit. A persistent background error retries every minute forever and would keep it awake 24/7.
- **Security:** OAuth 2.1 with 2FA consent is well done. But the legacy MCP API key is still **required** for MCP to exist at all, and it is a 2FA-less full-admin credential. With OAuth on, every MCP call also logs a false "invalid API key" warning.
- **Reliability:** an e-mail is given up after ~14 minutes of failures with no way to re-send. Migrations run before the app with no expand/contract rule and no rollback.
- **Top 3 actions:** decouple MCP from the API key and remove the key; give the background failure loop a back-off and tighten the sweep window/connection pool; write the expand/contract migration rule (and keep failed e-mails re-sendable).

---

## Status of the first analysis (same day, commit `a73161f`)

| Closed (verified in code) | Still open |
|---|---|
| D1 outbox poll → signal + sweeps (`Background/BackgroundWorkService.cs`) | A2 fakes run LINQ in memory (see A1 below) |
| D2 seeding/retention at start → sweep tasks; Production start-up opens no connection | A3 validation only at the edges (see A2 below) |
| I1 `autoPauseDelay: 15` (`infra/main.bicep:274`) | D4 `LIKE '%…%'` search (fine at this size; not repeated) |
| I2 budget (by hand, 10 USD – `docs/azure-setup.md:30`) | D5 retry + client ids (extended in D3 below) |
| I3 docs-only pushes skip the pipeline (`azure-pipelines.yml:26`) | I4 Bicep owns all app settings (see I2 below) |
| I5 Bicep build + lint in the Build stage | I6 expand/contract rule (see I1 below) |
| I7 smoke test also checks `/` and `/mcp` | P1 no output cache, P2 image lookup per request (see P2/P3) |
| S2 `/health/ready` needs a per-deployment key | S3 password-only 2FA enrolment (extended in S3 below) |
| S4 dummy hash for unknown e-mails (Phase 20, G2) | S5 accepted dev trade-offs (unchanged, not repeated) |
| A1/C1 account rules moved to Application (Phase 21) | S1 MCP key – **partly**: OAuth added, key still mandatory (S1) |
| C3 `FirstOrDefaultAsync`, C4 owner in the cancel query, D3 Category `RowVersion` | |
| T1/T2/T4 `BackgroundWorkTests` (idle app opens no connection, Production start-up) | |

---

## 1. Architecture

**What is good:** Domain → Application → Infrastructure → Web, enforced by `tests/eShopMonolith.ArchitectureTests`
(layer dependencies, visibility, MCP tool conventions, CSP in Razor). Application has no EF Core; account rules now
reach Identity through narrow ports (`IIdentityAccounts`, `ISecurityEvents`). Controllers and MCP tools call the same
services and follow one shape: validate → service → `Result` → view/tool result. `ToolResults` mirrors the
controllers' error mapping. Phase 18's background design (one service, signal + known retry + sweep only while the
database is in use) is clear and well documented.

### A1 – Application tests run LINQ in memory; production translates it to SQL – **Medium**
- **Where:** `src/eShopMonolith.Application/Interfaces/IRepository.cs` (expressions and `orderBy` delegates passed from
  Application), `tests/eShopMonolith.Application.Tests/Fakes/FakeRepository.cs`.
- **What:** services build filters such as `o.Customer != null && o.Customer.UserId == userId`
  (`Services/OrderService.cs:354,362`). The fakes evaluate them with LINQ-to-Objects.
- **Why it matters:** case sensitivity, null navigations and untranslatable expressions differ. An Application test can
  pass while SQL returns other rows or throws. `BasketService`, `CatalogService`, `OrderService`, `OrderAdminService`,
  `DiscountAdminService`, `ReviewModerationService`, `ReviewQueryService` have no Application tests and rely on
  integration tests only.
- **Fix:** keep the fakes for rules. For each query-heavy service, have one integration test for search, filter, paging
  and the empty case. Write the limit of the fakes in `docs/testing.md`.

### A2 – Validation happens only at the entrances – **Low**
- **Where:** controllers and `src/eShopMonolith.Web/Mcp/Tools/*.cs` call `IValidator<T>`; no Application service
  validates (e.g. `Mcp/Tools/ProductTools.cs:54,80`).
- **Why it matters:** a new entrance that forgets the validator falls back to domain guards (safe, but the messages are
  worse). It is a deliberate choice; it is just not enforced.
- **Fix:** add an architecture test: every controller action or tool that takes a `*Request` with a registered validator
  injects that validator.

### A3 – MCP's existence is tied to the legacy API key – **Medium** (see S1 for the security side)
- **Where:** `src/eShopMonolith.Web/Mcp/McpExtensions.cs:40-43` (`if (!options.IsEnabled) return`),
  `Options/McpOptions.cs:30-38` (`IsEnabled` = API key set and ≥ 32 chars and admin e-mail set).
- **What:** OAuth, the token endpoint, the clients' seeding (`OAuthOptions.Resource`) and `/mcp` exist only when
  `Mcp:ApiKey` is configured. The new mechanism depends on the configuration of the one it should replace.
- **Fix:** give MCP its own switch (e.g. `Mcp:Enabled` or "`Shop:PublicBaseUrl` + OAuth on"). Make the API key an
  optional, separately switchable second scheme. Then remove it (Phase 22, step 2 of K8).

---

## 2. Code quality

**What is good:** 0-warning build with analyzers, NuGet audit (`NuGetAuditMode=all`, `low`) and lock files in locked
mode. `CancellationToken` is passed everywhere; the few `CancellationToken.None` uses are deliberate and commented
(`OutboxProcessor.cs:266`, `ProductImageService.cs:79`). There is no `.Result`, `.Wait()` or `async void`. Logging is
source-generated and free of personal data, and comments explain the *why*. The largest classes are small now:
`AccountService` 230 lines, `OutboxProcessor` 215 lines.

### C1 – Every OAuth-authenticated MCP call logs "the API key is invalid" – **Medium**
- **Where:** `src/eShopMonolith.Web/Mcp/McpApiKeyAuthenticationHandler.cs:47-50` and `87-98`; the policy at
  `Mcp/McpExtensions.cs:56-59`.
- **What:** the policy authenticates with **both** schemes. The API key handler treats any `Authorization: Bearer …`
  as an API key. An OAuth access token therefore never matches, so `McpLog.InvalidApiKey` (Warning) is written and the
  scheme fails. Then the OAuth scheme succeeds and the call works.
- **Why it matters:** the one security warning that should mean "someone is guessing the key" fires on every
  legitimate call. You learn to ignore it, and it eats into the 0.1 GB/day Log Analytics cap. No test notices it
  (`McpOAuthTests` does not check the log).
- **Fix:** in the key handler, return `NoResult()` for a bearer value that is not key-shaped, or run the OAuth scheme
  first and skip the key check when it succeeded. Best: remove the key (S1). Add a test "an OAuth call writes no
  InvalidApiKey entry".

### C2 – The OAuth seeder rewrites both clients and scopes on every app start – **Low**
- **Where:** `src/eShopMonolith.Infrastructure/Seed/OAuthClientSeeder.cs:45-46, 77-80`
- **What:** `UpdateAsync` runs unconditionally for 2 scopes and 2 applications in the first sweep of every process. That
  means 4 UPDATEs, new concurrency tokens, and a cleared OpenIddict cache, even when nothing changed.
- **Fix:** compare the descriptor with the stored one (`PopulateAsync` + equality on redirect URIs/permissions/resource),
  and update only on a difference.

### C3 – Same batched-delete loop in two places – **Low**
- **Where:** `Infrastructure/Auditing/AuditTrailCleanup.cs:16-25`, `Application/Services/OutboxProcessor.cs:280-296`
- **Fix:** optional. A tiny helper `DeleteInBatchesAsync(Func<Task<int>>, batchSize)`. Not worth a phase on its own.

---

## 3. Data access (EF Core / Azure SQL)

**What is good:** one `AppDbContext` (Identity, shop and OpenIddict tables, one migration history). Reads are
`AsNoTracking` projections, and writes are tracked. `rowversion` is on Product, Order, Discount, Review and Category.
Unique indexes back the rules: basket line, review per customer + product, order number, category name, customer per
user. The outbox has filtered indexes that fit the claim (`UPDLOCK, READPAST, ROWLOCK` + lease). There are 13 linear,
add-only migrations, and a test that fails when the model has no migration. Customer deletion uses a `Serializable`
transaction with the reasoning written down. The SQL user has only `db_datareader` + `db_datawriter`
(`scripts/grant-sql-access.cs:64-72`). There is no N+1: catalog, customers and activity are single projections.

### D0 – Every code path that touches the database outside a user request

| # | Path | When | DB work | Wakes a paused DB? | File |
|---|---|---|---|---|---|
| 1 | Outbox on **signal** | right after a request committed an outbox row | claim + send + save per message | no (the request just used it) | `Infrastructure/Background/BackgroundWorkService.cs:61-74`, `Interceptors/OutboxSignalInterceptor.cs` |
| 2 | Outbox **known retry** | after a failed send: 2, 4, … s, capped at 5 min, 10 attempts (~14 min) | claim + send | rarely (usually still awake) | `BackgroundWorkService.cs:58-59,74`; `Domain/Entities/OutboxMessage.cs:22,25,103-120` |
| 3 | **Failure retry** of a round | after a round that threw: every `FailureRetryDelay` (1 min), **no back-off, no limit** | claim | **yes** – see D1 | `BackgroundWorkService.cs:76-82`; `Options/BackgroundWorkOptions.cs:28` |
| 4 | **Sweep** | ≤ every 5 min, only if a request used the DB in the last 5 min | claim; outbox retention (hourly); audit retention (daily); OAuth pruning (daily); identity + OAuth seeding (once per process) | no, but **extends** awake time – see D2 | `BackgroundWorkService.cs:65-66,84-88`; `BackgroundWorkOptions.cs:16,22`; the four `ISweepTask`s |
| 5 | `/health/ready` | only with the per-deployment key (pipeline) | `CanConnect` + blob `Exists` | yes (on purpose) | `Web/Extensions/HealthCheckExtensions.cs:28-48` |
| 6 | Pipeline: migration bundle | every non-docs push to `main` | connect + `__EFMigrationsHistory` (+ DDL) | yes | `azure-pipelines.yml:246-257` |
| 7 | Pipeline: SQL access script | every deploy | connect + role checks | already awake | `azure-pipelines.yml:260-266`; `scripts/grant-sql-access.cs` |
| 8 | Pipeline: smoke test | every deploy | path 5 + `GET /` (catalog queries) | already awake | `azure-pipelines.yml:282-313` |
| 9 | Development only | local start | `MigrateAsync` + seeding | – | `Web/Extensions/DatabaseStartupExtensions.cs:30-34` |

**Do not touch the database:** process start in Production/Testing (`Program.cs:53`); `/health`; static files; the
anonymous basket badge (`ViewComponents/BasketBadgeViewComponent.cs:13`); a failed API key (compared before any lookup);
OAuth discovery.

**Inside requests, but worth knowing for cost:** the security-stamp check every 5 min per signed-in session
(`InfrastructureServiceCollectionExtensions.cs:192-210`). Each MCP call costs 3–4 queries: token entry, authorization
entry, `AdminLookup` with roles, lockout and 2FA (`Services/AdminLookup.cs:250-263`). Each image costs 1 query.
**Anonymous** `/connect/authorize?client_id=…` and `/connect/token` cost an application lookup each (D4).

### D1 – A persistent background error retries every minute forever and keeps the database awake – **Medium (cost)**
- **Where:** `src/eShopMonolith.Infrastructure/Background/BackgroundWorkService.cs:76-82`
  (`retryAtUtc = signalled || retryDue ? now + settings.FailureRetryDelay : retryAtUtc`)
- **What:** after a failed round with real work, the next attempt is due in 1 min. That attempt is itself `retryDue`,
  so a failure that does not go away reschedules itself every minute with no back-off and no ceiling. Examples: the
  claim SQL no longer matching the schema, a permission removed from the app's SQL user, or a bug in the claim path.
- **Why it matters:** each attempt opens a connection. With auto-pause at 15 min the database never pauses: about
  1.3M vCore-s/month, roughly $150–200, until somebody notices. Each attempt also logs a Warning, which fills the log
  cap.
- **Fix:** exponential back-off on consecutive failures (1 → 2 → 4 … → 60 min), reset on success. After N failures in
  a row, log once at Error/Critical and wait for the next foreground use instead of retrying on a timer. Add a
  `BackgroundWorkTests` case with a claim that always throws: assert the number of connections over a simulated hour.

### D2 – Sweeps and pooled connections keep the database awake beyond the 15-min auto-pause – **Medium (cost)**
- **Where:** `src/eShopMonolith.Infrastructure/Options/BackgroundWorkOptions.cs:16,22` (`SweepInterval` = 5 min,
  `ActivityWindow` = 5 min); `InfrastructureServiceCollectionExtensions.cs:134` (default SqlClient pooling).
- **What:**
  1. A visit at T can be followed by a sweep up to T+5 min. The sweep's connection restarts the 15-min pause timer, so
     the pause comes at ≈T+20 instead of T+15. The comment "so a sweep never keeps it from pausing" is true, but it
     still adds billed time.
  2. Serverless auto-pause needs **0 sessions** for the whole delay. After the last query, SqlClient keeps the physical
     connection open in its pool. It prunes idle connections only after about 4–8 min, so the timer effectively starts
     4–8 min late. This applies to every visit.
- **Why it matters:** a visit costs about 20–28 billed minutes instead of 15, roughly 30–85 % more vCore-s per wake.
  With the free 100k vCore-s that is about 60 instead of about 110 isolated visits per month.
- **Fix:** set `ActivityWindow` to 1 min. It is allowed: it must be ≥ `CheckInterval` (30 s). Then a sweep happens at
  most about 1 min after a request. Have the background loop clear the pools when nobody used the database for a
  couple of minutes: `SqlConnection.ClearAllPools()` is in-memory and makes no DB call. **Verify first** in Azure
  (portal → database → Metrics → "Sessions count", or `sys.dm_exec_sessions` while it is awake) to see how long the
  app's session stays open after the last request.

### D3 – A transient retry inside `ExecuteInTransactionAsync` re-runs the work on a dirty change tracker – **Low**
- **Where:** `src/eShopMonolith.Infrastructure/Context/AppDbContext.cs:102-120`; callers
  `Application/Services/AccountService.cs:52-66` (registration) and `104-125` (deletion).
- **What:** the tracker is cleared only after the *final* failure, not between attempts.
  - **Registration:** if attempt 1 failed after `customers.Add`, its `Customer` (Added, pointing to the rolled-back
    user) is still tracked. Attempt 2 then inserts it again next to the new one, and you get an FK violation
    (`CommonErrors.InUse`).
  - **Commit:** if the commit itself fails after succeeding, the retry finds `Unchanged` entities, or reports
    `EmailTaken` for an account that exists.
- **Why it matters:** rare, because a resuming database fails at `BeginTransaction`, before any work. But when it
  happens, the customer sees a misleading error.
- **Fix:** call `ChangeTracker.Clear()` at the start of each attempt, inside `strategy.ExecuteAsync` (the work reloads
  what it needs anyway). For the commit case, accept it and write it down.

### D4 – Anonymous OAuth endpoints can wake the database and have no rate limit – **Low (cost)**
- **Where:** `src/eShopMonolith.Web/Controllers/AuthorizationController.cs:39-41` and OpenIddict's `/connect/token`
  (`Mcp/OAuth/McpOAuthExtensions.cs:330-331`). There is no `EnableRateLimiting` (`Program.cs:80` applies only named
  policies).
- **What:** OpenIddict looks up `client_id` in the database before the passthrough. Unknown ids are not cached.
- **Why it matters:** the catalog home page can do the same, so it is not a new class of risk. But these are not
  product pages, and a scanner hitting them keeps the database awake.
- **Fix:** apply the `Auth` rate-limit policy to `/connect/*` (in the policy callback, or as endpoint metadata on the
  passthrough controller plus a small middleware for the token endpoint).

---

## 4. Security

**What is good:**
- Antiforgery on every unsafe method, a strict CSP without `unsafe-inline`, with a Razor test that keeps it so. HSTS,
  host filtering and no `Server` header.
- Entra-only SQL, no storage or App Insights keys, Key Vault through RBAC, a user-assigned identity, basic publishing
  credentials off.
- The admin area needs 2FA. The remember-device cookie is checked against the current security stamp on every sign-in
  (`Identity/ShopSignInManager.cs:56-64`).
- OAuth 2.1 is done properly:
  - pre-registered public clients, PKCE required, resource indicators/audience;
  - a consent page only for an admin signed in with 2FA (`AuthorizationController.cs:60-64`);
  - 15-min access tokens and rotating refresh tokens with a reuse leeway;
  - token and authorization entry validation, so revocation is immediate;
  - every token revoked on password change or reset, an authenticator reset and "forget devices";
  - `IsActiveAdminAsync` checked on every call;
  - write tools gated by the `mcp:write` scope.
- No secrets in the repo (Bicep parameters hold object ids only; the readiness key comes from an environment variable
  with no default).

### S1 – The MCP API key is still a mandatory, 2FA-less, non-expiring full-admin credential – **Medium**
- **Where:** `src/eShopMonolith.Web/Mcp/McpApiKeyAuthenticationHandler.cs:38-73` (both scopes, line 57-58),
  `Options/McpOptions.cs:30-38`, `Extensions/KeyVaultExtensions.cs` (Key Vault read once at start),
  `docs/azure-setup.md:185-205`.
- **What:** OAuth now gives 2FA-backed, scoped, revocable, expiring tokens. The key still grants read **and** write,
  never expires, and does not need 2FA ("2FA enabled" is a condition, not a factor). It cannot be switched off
  without switching off MCP (A3). Rotation needs a restart.
- **Why it matters:** a leak of the Claude connector configuration or of the Key Vault secret gives admin writes. That
  includes cancelling orders, changing prices and creating discounts, which a prompt injection in a review text could
  also try to steer.
- **Fix:** OAuth is proven in Azure (the claude.ai connector works), so do K8 step 2. Decouple the switch (A3), delete
  `Mcp--ApiKey`, and remove the key scheme and its tests. If a key must stay for scripts, make it read-only (only
  `mcp:read`).

### S2 – Admin 2FA is enforced by a base-class filter that no test requires – **Low**
- **Where:** `src/eShopMonolith.Web/Areas/Admin/Controllers/AdminControllerBase.cs:95-104`;
  `tests/eShopMonolith.ArchitectureTests/WebConventionTests.cs` (checks sealed/naming, not the base class).
- **What:** a new admin controller that derives from `Controller` with `[Area("Admin")][Authorize(Roles = Admin)]`
  would accept a password-only session.
- **Fix:** add an architecture test, "every controller in `…Areas.Admin.Controllers` derives from `AdminControllerBase`".
  Or turn the 2FA check into an authorization policy (`RequireClaim(amr, mfa|remembered)`) on the area.

### S3 – The seed admin password stays valid in Key Vault and re-creates a 2FA-less admin – **Low**
- **Where:** `src/eShopMonolith.Infrastructure/Seed/IdentitySeeder.cs:47-51, 76-85`; `docs/azure-setup.md:150-164`.
- **What:** in every process, the first sweep creates the admin from `Seed--Admin--Password` whenever no user is in the
  `Admin` role. The runbook never says to delete the secret. A deleted or demoted admin (or a reset 2FA) means the
  first sign-in with that password can enrol a new authenticator (password-only enrolment, Phase 16).
- **Fix:** add to the runbook: delete `Seed--Admin--Password` after the first sign-in. Optionally log a Warning when the
  seed secrets exist while an admin already exists.

### S4 – Failed MCP authentication is not rate-limited and logs at Warning – **Low**
- **Where:** `Web/Extensions/RateLimitingExtensions.cs:30-31` (the limiter runs after authorization, so only
  authenticated calls count); `Mcp/McpLog.cs:279-280`.
- **What:** a script spraying `/mcp` with wrong keys gets 401s at full speed. Each one is a Warning in App Insights.
- **Why it matters:** the key (≥ 192 bits) cannot be guessed. But the daily Log Analytics cap (0.1 GB) can be filled,
  which blinds telemetry for the rest of the day.
- **Fix:** an IP-based limiter that also counts 401s (a small middleware before `UseAuthentication` for `/mcp`), or log
  failed attempts at Debug with a counter metric instead.

### S5 – Data Protection keys (cookies, OAuth tokens) are App Service defaults, unencrypted at rest – **Low (dev-acceptable)**
- **Where:** no `AddDataProtection()` in `src/` (the comment in `infra/main.bicep:117-119` relies on `/home`).
- **What:** since Phase 22, the same keys also protect refresh tokens (14 days) and authorization codes. Whoever can read
  `/home` (Kudu/SSH with Entra rights) can forge auth cookies for up to 5 minutes at a time (the stamp check interval).
- **Fix (prod):** `PersistKeysToAzureBlobStorage` + `ProtectKeysWithAzureKeyVault`, with the existing identity.

---

## 5. Infrastructure & CI/CD

**What is good:**
- Idempotent Bicep with stable names and deterministic role-assignment GUIDs, and least-privilege roles. The pipeline
  is ABAC-limited to five roles.
- The SQL database in Bicep matches the portal (`BillOverUsage`, 1 max vCore, 10 GB, auto-pause 15), so there is no
  drift there.
- The Build stage restores in locked mode and runs the Bicep build and lint with warnings as errors, then unit and
  integration tests (Testcontainers).
- Deploy has a what-if preview, an exclusive environment lock, a self-contained migration bundle, an idempotent grant
  script with resume retries, and a three-part smoke test with a per-deployment readiness key.
- Docs-only pushes run nothing. A budget alert exists.

### I1 – Migrations run before the app, with no expand/contract rule and no rollback path – **Medium**
- **Where:** `azure-pipelines.yml:246-257` (migrations), `270-276` (app), `282-313` (smoke test); `docs/ways-of-working.md`
  (no rule).
- **What:**
  - The old app runs against the new schema during the deploy. If the smoke test fails, the schema stays migrated and
    the old code keeps running.
  - There is no slot (F1) and no `Down` step.
  - All 13 migrations only add today, so nothing has broken yet.
- **Why it matters:** the first rename or drop would break the running version. Example: renaming an `OutboxMessages`
  column breaks `OUTPUT inserted.*` in `Repositories/OutboxRepository.cs:240-250`, and with D1 that becomes an
  every-minute loop.
- **Fix:** write the expand/contract rule (add → deploy → remove in a later release). Add an integration test that fails
  on `DropColumn`/`RenameColumn`/`DropTable` in `Up()` of migrations newer than a marker, unless they are allow-listed.

### I2 – Bicep owns the whole app-settings list, and the readiness key changes it on every deploy – **Low**
- **Where:** `infra/main.bicep:135-192` (`siteConfig.appSettings`), `167-169` (`Health__ReadyKey`);
  `azure-pipelines.yml:230-233`.
- **What:**
  - Any setting added in the portal (a log level, `BackgroundWork__…`) silently disappears on the next push.
  - Because the key is new each time, every deploy changes the settings. That restarts the **old** app before the
    migrations, and the what-if always shows a diff.
- **Fix:** write "settings only in Bicep" in `azure-setup.md`. The extra restart is harmless now (start-up opens no
  connection), so just note it.

### I3 – Smoke-test failure leaves a half-deployed environment and nothing tells the owner – **Low**
- **Where:** `azure-pipelines.yml:282-313`
- **What:** a red run is the only signal. There is no rollback (no slot on F1). OAuth discovery is not checked.
- **Fix:** add `GET /.well-known/oauth-protected-resource` (no DB) to the smoke test. Write a manual rollback (re-run the
  last green run's Deploy stage) in `azure-setup.md`.

### I4 – `ubuntu-latest` and floating SDK patch – **Low**
- **Where:** `azure-pipelines.yml:38`, `global.json` (`rollForward: latestPatch`)
- **Why it matters:** an image change can alter Docker, the az CLI or Bicep behaviour between two identical commits. It
  is mostly harmless, since lock files pin packages.
- **Fix:** optional: pin `ubuntu-24.04`.

### Cost overview (dev, current settings)
| Resource | Expected | Risk |
|---|---|---|
| App Service F1 | $0 | 60 CPU-min/day quota: a crawl plus Identity hashing could exhaust it (the site stops until the next day) |
| Azure SQL serverless (free offer, overage billed) | $0 while < ~55 awake hours/month | **D1** (24/7 in a failure loop), **D2** (+5–13 min per visit), D4 |
| Storage, Key Vault, ACS | cents | ACS per e-mail; registration and reset are throttled |
| Log Analytics / App Insights | ≤ free 5 GB (0.1 GB/day cap) | C1/S4 warnings fill the cap; `/images` is traced (P3) |

---

## 6. Tests

**What is good:** about 500 test cases (attribute counts: Domain 88, Application 197, Architecture 26, Integration 184;
theories expand). The integration tests run the real app against SQL Server and Azurite (Testcontainers). Highlights:
- `BackgroundWorkTests`: an idle app opens no connection, and Production start-up opens none either.
- `ReadinessKeyTests`, `McpOAuthTests`: the whole flow, PKCE, refresh reuse, revocation, 2FA off.
- `UnitOfWorkTransactionTests`, concurrency tests (parallel outbox processors, stock conflict), CSP/Razor checks and the
  migration check.
The tests are named as sentences and assert behaviour.

### T1 – Missing tests for the cost/security regressions found above – **Medium**
- **Where:** `tests/eShopMonolith.IntegrationTests/BackgroundWorkTests.cs`, `McpOAuthTests.cs`,
  `tests/eShopMonolith.ArchitectureTests/WebConventionTests.cs`
- **Missing:**
  - a claim that always throws → bounded connections per hour (D1);
  - "an OAuth call logs no InvalidApiKey" (C1);
  - "every admin controller derives from `AdminControllerBase`" (S2);
  - a transient failure inside `ExecuteInTransactionAsync` → a correct result (D3; inject a `DbCommandInterceptor` that
    throws a transient `SqlException` once).

### T2 – Query-heavy services are tested only through pages – **Low**
- **Where:** see A1. There are no Application tests for 7 services, and the integration tests cover their main paths.
- **Fix:** add the edge cases at the SQL level: basket line limit, quantity above stock, a stale discount token, search
  with mixed case.

### T3 – The Web project has no unit-test project – **Low**
- **Where:** noted in `docs/prompts/19-readiness-key-bicep-check.md` (Status).
- **What:** `SecretComparer`, `ToolResults`, `ModelStateExtensions` and `UrlHelperExtensions` are tested only end to end.
- **Fix:** fine as long as each has an integration path. Add a project only if Web logic grows.

---

## 7. Performance & reliability

**What `/health/ready` checks:** `AddDbContextCheck<AppDbContext>` (`CanConnectAsync`) and `BlobStorageHealthCheck`
(container `ExistsAsync`; missing = healthy) – only with the deployment's key, otherwise a bare 404 with no check
(`Web/Extensions/HealthCheckExtensions.cs:20-48`). It does **not** check Key Vault (read at start; failure = no start),
ACS, the OpenIddict tables or the outbox backlog. That is the right scope for a deploy gate. `/health` is liveness
with no dependency, and on paid tiers it is the App Service health-check path.

**What is good:** no N+1; catalog = count + page + discounts + categories; images `immutable` for a year; SQL retry on
failure with a 60-s connect timeout; blob retries + timeout; the outbox lease is never overrun (send timeout < remaining
lease); outbox saved per message (at-least-once, no batch resend); traces skip health/static files and parentless SQL spans.

### P1 – An e-mail is given up after ~14 minutes of failures, with no way to re-send – **Medium (reliability)**
- **Where:** `src/eShopMonolith.Domain/Entities/OutboxMessage.cs:22,25,103-120` (10 attempts, 2 s doubling, cap 5 min
  ⇒ ≈ 810 s in total); no admin action or MCP tool to re-queue.
- **What:** a 15-minute ACS outage or a quota block permanently fails every order and account e-mail in that window.
  They are kept for 90 days, but nothing sends them again.
- **Why it matters:** customers miss "order received" or "reset password" e-mails, and nobody is told. The Error log
  entry is the only trace.
- **Fix:** stretch the back-off (cap 1 h, about 24 h in total). Or add a "re-send failed" admin action (domain method
  `OutboxMessage.Requeue()`) and an alert on the `OutboxOutcomes.GivenUp` metric.

### P2 – No output caching for anonymous catalog pages – **Low (cost)**
- **Where:** `src/eShopMonolith.Web/Controllers/HomeController.cs:19-32`, `ProductsController.cs`;
  `Application/Services/CatalogService.cs`
- **What:** each anonymous view or crawler hit runs about 4 queries.
- **Fix:** `AddOutputCache` for signed-out GETs of `/` and product details (60–300 s, vary by query), evicted by tag
  from the admin product, category and discount services. It does not prevent a wake, but it shortens how long a crawl
  keeps the database busy.

### P3 – Each image costs one SQL query and is traced – **Low**
- **Where:** `Application/Services/ProductImageService.cs:83-99`, `Web/Controllers/ImagesController.cs:18-39`,
  `Web/Observability/ObservabilityExtensions.cs:81-89` (`/images` not filtered)
- **Fix:** a small `IMemoryCache` of `(productId, imageId) → (blobName, isActive)` (1–5 min), and add `/images` to
  `IsWorthTracing`.

---

## Prioritised action list (top 10)

### Quick wins (< 1 h each)
1. **Back-off for the background failure loop** (1 → 60 min, reset on success) plus a test. *(D1, T1)*
2. **`BackgroundWork:ActivityWindow` = 1 min**, then measure the session count after a visit in Azure before deciding on
   pool clearing. *(D2)*
3. **Stop the false "invalid API key" warning** for bearer tokens that are not key-shaped, plus a test. *(C1)*
4. **Runbook:** delete `Seed--Admin--Password` after the first sign-in, "settings only in Bicep", and manual rollback.
   *(S3, I2, I3)*
5. **Architecture test:** every admin controller derives from `AdminControllerBase`. *(S2)*

### Medium (half a day to two days)
6. **Decouple MCP from the API key and remove the key** (K8 step 2); a read-only key only if really needed. *(A3, S1, C1)*
7. **Expand/contract rule plus a migration guard test.** *(I1)*
8. **Outbox: longer back-off and a "re-send failed" action** (admin page or MCP tool), plus an alert on given-up
   messages. *(P1)*
9. **Clear the change tracker per attempt in `ExecuteInTransactionAsync`**, with a transient-fault test; rate-limit
   `/connect/*`. *(D3, D4)*

### Larger refactor
10. **SQL-level tests for the query-heavy services**, and output caching plus the image lookup cache for anonymous
    traffic. *(A1, T2, P2, P3)*
