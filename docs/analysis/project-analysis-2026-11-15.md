# eShopMonolith – project analysis (2026-11-15)

Read-only review of the whole repository at commit `a2bdd55` (main). Nothing was changed except this file.
The cost figures are estimates: check them in the Azure pricing calculator for Germany West Central.

## Executive summary

- **The code is in good shape.** The layers are clean and checked by architecture tests. The entities are rich, every
  use case saves once, and optimistic concurrency covers the entities that matter. There are about 450 tests: unit,
  architecture and Testcontainers integration tests. Security is better than in most production apps: CSP, Entra-only
  SQL, no keys anywhere, and 2FA for the admin.
- **The main risk is cost, not code.** The SQL database now bills overage (`BillOverUsage`), but several code paths open
  database connections with no user request behind them. The outbox polls every 5 s for as long as the app runs, every
  cold start seeds Identity and deletes old audit/outbox rows, and every push to `main` (docs too) runs migrations, the
  SQL grant script and a readiness probe that needs the database. Each of these keeps the database awake for at least 60
  more minutes.
- **On F1 this cost has a limit only because the app sleeps.** Switching the plan to B1 (an allowed parameter, with
  Always On) would keep the database awake 24/7. At the 0.5 vCore minimum that is roughly **$150–200 per month**.
- Other findings: the MCP API key is a long-lived admin credential with no second factor. `/health/ready` is anonymous
  and wakes the database. Bicep rewrites all App Service settings on every deploy. `AccountService` (519 lines) holds
  account rules in Infrastructure, where unit tests cannot reach them.
- **Top 3 actions:** set auto-pause to 15 min and add a budget alert; make the outbox wait for a signal instead of
  polling; take seeding and retention out of startup and skip deploys for docs-only pushes.

---

## 1. Architecture

**What is good:** Domain → Application → Infrastructure → Web, with dependencies pointing inwards. This is enforced by
`tests/eShopMonolith.ArchitectureTests/LayerDependencyTests.cs`. Application references only FluentValidation and
abstractions (no EF Core), and Web uses Infrastructure only in the composition root (`Program.cs`, `Extensions/*`).
The services follow one pattern: validate at the edge, `DomainResult.Try` → entity method → one `SaveChangesAsync` →
`Result`. Controllers and MCP tools call the same services, so a use case behaves the same whichever way it is entered.

### A1 – Account rules live in Infrastructure, outside the Application layer – **Medium**
- **Where:** `src/eShopMonolith.Infrastructure/Services/AccountService.cs:28-519`
- **What:** `AccountService` is not a thin Identity wrapper, despite its summary (line 22). It holds business rules:
  open orders block deleting an account and the finished ones are anonymised (343-403), account e-mails are throttled
  (491-511), registration creates the user, the customer and the outbox message (262-323), and it writes audit events.
  It uses `AppDbContext` directly (`db.Customers`, `db.Orders`, `db.Set<OutboxMessage>()`).
- **Why it matters:** these rules skip the repository/unit-of-work convention (decision 1). They cannot be
  unit-tested with the fakes, because the integration tests are the only way in. They are also the most
  security-sensitive rules in the app.
- **Fix:** keep a small `IIdentityGateway` in Infrastructure (create user, check password, tokens, 2FA calls). Move the
  rules (open-order check, anonymising, throttling, which e-mail to queue) into an Application `AccountService` that
  uses repositories. Splitting the class also helps with C1.

### A2 – Application unit tests run LINQ in memory, but production translates it to SQL – **Medium**
- **Where:** `src/eShopMonolith.Application/Interfaces/IRepository.cs:376-389` (expressions and
  `Func<IQueryable<T>, IOrderedQueryable<T>>` passed in from Application), `tests/eShopMonolith.Application.Tests/Fakes/FakeRepository.cs`
- **What:** services build the EF queries as expressions (e.g. `CatalogService.cs:29-37`, `OrderAdminService.cs:25-30`).
  The fakes run them with LINQ-to-Objects.
- **Why it matters:** the two can behave differently. String comparison is case-sensitive in memory but
  case-insensitive in SQL. A null navigation throws in memory but is NULL in SQL. Some expressions do not translate at
  all. An Application test can pass while the query fails or returns different rows in SQL. Integration tests cover
  many queries, but not all of them (see section 6).
- **Fix:** add a short integration test per query-heavy service: search, filters, paging and the empty case against
  SQL Server. Name the fakes' limit in `docs/testing.md`.

### A3 – Input validation happens only at the edges – **Low**
- **Where:** 53 `ValidateAsync`/`IValidator` uses in `src/eShopMonolith.Web` (controllers + `Mcp/Tools/*.cs`). None of
  the `src/eShopMonolith.Application/Services/*` validate.
- **What:** each entrance (controller action, MCP tool) has to remember to call the validator before the service.
- **Why it matters:** a new entrance (another tool, an API) that forgets it reaches the service without validation. The
  domain guards stop invalid state, but the user then gets a domain message instead of field errors. That is safe but
  inconsistent.
- **Fix:** keep it this way, since it is a deliberate choice. Add an architecture test: "every MCP tool or controller
  action that takes a `*Request` with a registered validator injects that validator".

---

## 2. Code quality

**What is good:** `CancellationToken` is passed almost everywhere. The only `CancellationToken.None` uses are deliberate
and commented (`OutboxProcessor.cs:134`, `ProductImageService.cs:55,60,79`). There is no `.Result`, `.Wait()` or
`async void`. Logging uses source-generated `[LoggerMessage]` and keeps personal data out of logs. Comments explain the
*why*. Warnings are errors.

### C1 – `AccountService` is a 519-line class with five jobs – **Medium**
- **Where:** `src/eShopMonolith.Infrastructure/Services/AccountService.cs` (login 41-117, 2FA 119-232, registration
  262-323, deletion 343-403, e-mail/reset 405-516)
- **Why it matters:** this is the most security-sensitive code, and also the hardest to review. Each change risks
  side effects on the other jobs, because they share `db`, the change tracker and `ChangeTracker.Clear()` calls (317, 397).
- **Fix:** split it into `SignInService`, `TwoFactorService` and `AccountLifecycleService` (see A1).

### C2 – Duplicated background-loop and batch-delete code – **Low**
- **Where:** `src/eShopMonolith.Infrastructure/Messaging/OutboxBackgroundService.cs:66-76` and
  `src/eShopMonolith.Infrastructure/Auditing/AuditRetentionService.cs:46-56` (same `WaitAsync`);
  `AuditTrailCleanup.cs:16-25` and `OutboxProcessor.cs:151-157` (same delete-in-batches loop).
- **Fix:** add a small `PeriodicWorker` base class and an `ExecuteDeleteInBatchesAsync` helper. This is not urgent. It
  becomes worth doing when S1/R1 change both loops anyway.

### C3 – Single-item reads through the list API – **Low**
- **Where:** `CatalogService.cs:48-60`, `OrderService.cs:26-30`, `OrderAdminService.cs:36-37`,
  `ProductImageService.cs:87-92`. Each calls `GetAsync(...)`, then checks `Count == 0` and reads `found[0]`.
- **Fix:** add `Task<TResult?> FirstOrDefaultAsync<TResult>(selector, filter)` to `IRepository<T>`. It is shorter and
  makes "one row" explicit in the SQL (`TOP 1`).

### C4 – Customer cancel loads someone else's order before checking ownership – **Low**
- **Where:** `src/eShopMonolith.Application/Services/OrderService.cs:35-38`
- **What:** `GetWithLinesAsync` loads the order with customer, lines and products, and only then compares `UserId`.
- **Fix:** filter by owner in the query (`GetWithLinesAsync(orderId, userId)`). This saves a 3-join read on a guessed id.

---

## 3. Data access (EF Core / Azure SQL)

**What is good:** one `AppDbContext`. Reads are `AsNoTracking` projections and writes are tracked. Products, orders,
discounts and reviews have `rowversion`. Unique indexes back the rules (basket per customer, review per
customer+product, order number). The filtered outbox index fits the claim query. The claim uses
`UPDLOCK, READPAST, ROWLOCK` and a lease. A test checks that every model change has a migration
(`HealthAndWiringTests.cs:40`). Retention uses batched `ExecuteDelete`. `DeleteCustomerAsync` uses a serializable
transaction with the reason written down. The 12 migrations are linear and small.

### D0 – Every code path that touches the database outside a user request

| # | Code path | When | DB work | File |
|---|---|---|---|---|
| 1 | **Outbox claim** | **every 5 s** for the app's whole lifetime | `UPDATE … OUTPUT` on `OutboxMessages` | `Messaging/OutboxBackgroundService.cs:24,34,56`; `Options/OutboxOptions.cs:9`; `Repositories/OutboxRepository.cs:19-39` |
| 2 | Outbox retention | first round after **every start** (`lastCleanup = MinValue`), then hourly | batched `DELETE` | `OutboxBackgroundService.cs:26,40-44`; `OutboxOptions.cs:18` |
| 3 | Audit retention | **at every start** (do-while runs first), then daily | batched `DELETE` | `Auditing/AuditRetentionService.cs:23-43` |
| 4 | Identity seeding | **every Production start**, before the app answers | `RoleExists` × roles, `GetUsersInRole(Admin)` (+ inserts the first time) | `Web/Program.cs:51`; `Web/Extensions/DatabaseStartupExtensions.cs:25-34`; `Seed/IdentitySeeder.cs:21-90` |
| 5 | `/health/ready` | on demand, **anonymous, no rate limit**; pipeline smoke test | `CanConnect` (+ blob `Exists`) | `Web/Extensions/HealthCheckExtensions.cs:18,27` |
| 6 | Pipeline: migration bundle | every push to `main` | connect + `__EFMigrationsHistory` | `azure-pipelines.yml:209-221` |
| 7 | Pipeline: grant SQL access | every push to `main` | connect + role checks | `azure-pipelines.yml:223-231`; `scripts/grant-sql-access.cs` |
| 8 | Pipeline: smoke test | every push to `main` (up to 20 tries) | path 5 | `azure-pipelines.yml:245-256` |
| 9 | App restart after deploy | every push to `main` | paths 2, 3 and 4 run again | – |
| 10 | Development only | local start | `MigrateAsync` + seeding | `DatabaseStartupExtensions.cs:21-24` |

These touch the database **inside** a request, but are worth knowing about for cost: the security-stamp check, once
every 5 min per signed-in session (`InfrastructureServiceCollectionExtensions.cs:137`); `AdminLookup` on every MCP call
(`Services/AdminLookup.cs:18-25`); the layout badges on every page (`ViewComponents/BasketBadgeViewComponent.cs`, the two
admin badge components); one product lookup per image request (`ProductImageService.cs:87`).

These do **not** touch the database: `/health` (liveness, `Predicate = _ => false`), the App Service health ping (only
on paid SKUs, on `/health`), Data Protection (file system), and failed MCP authentication (the key is compared before
any lookup).

### D1 – The outbox poll keeps the serverless database from pausing – **Critical (cost)**
- **Where:** `OutboxOptions.cs:9` (`PollInterval = 5 s`), `OutboxBackgroundService.cs:27-56`, `infra/main.bicep:22,119,259-261`
- **What:** while the process runs, there is one claim query every 5 s. With `autoPauseDelay: 60` the database pauses
  only 60 min after the **process** stops, not 60 min after the last visitor.
- **Why it matters:** with `BillOverUsage` nothing pauses the database at the free limit any more. Every awake hour
  costs at least 0.5 vCore × 3600 s = 1,800 vCore-s. The free 100,000 vCore-s cover only about **55 awake hours per
  month**.
  - On **F1** the app unloads about 20 min after the last request, so one visit ≈ 20 + 60 = 80 min awake ≈ 2,400 vCore-s.
    About 40 visits by crawlers or uptime checkers, spread over a month, use up the free amount.
  - On **B1+** (`alwaysOn: true`, line 119) the process never stops, so the database **never pauses**. That is about
    1.3M vCore-s per month, or roughly $150–200 per month. One parameter change in `main.dev.bicepparam:7` is enough.
- **Fix (in order of value):**
  1. Wake the outbox on a signal. After a `SaveChanges` that added `OutboxMessage` rows, signal an in-process
     `SemaphoreSlim`/`Channel`. Keep a slow fallback poll (e.g. every 10–15 min), only for retries whose
     `NextAttemptAtUtc` has come and for messages written by another instance.
  2. As a cheaper step, back off: after N empty rounds, wait longer (5 s → 1 min → 10 min), and reset when a signal comes.
  3. Add an integration test: "an idle app runs no SQL for X minutes", with `FakeTimeProvider` and the SqlClient
     diagnostic listener.

### D2 – Seeding and retention run on every cold start – **High (cost / startup latency)**
- **Where:** `Program.cs:51`; `DatabaseStartupExtensions.cs:25-34`; `AuditRetentionService.cs:24-43`; `OutboxBackgroundService.cs:26`
- **What:** on F1 a cold start happens after every idle period. Each one connects to the database three times before
  any user needs it (paths 2–4 in D0). Seeding is `await`ed **before** `app.RunAsync()`. If the database is paused, the
  first request waits for the database to resume (up to about 1 min). `EnableRetryOnFailure` retries up to 6 times with
  delays of up to 30 s.
- **Why it matters:** a request for `/health`, a static file or a crawler 404 still wakes the database (60+ min billed)
  and makes the cold start slower.
- **Fix:**
  - Seed from the pipeline (a `--seed-only` switch, or a step after migrations), not at app start. The comment in
    `DatabaseStartupExtensions.cs:11` already says the schema comes from the pipeline. The roles and admin can come
    from there too.
  - Retention: start with the timer (`while (await WaitAsync(...))` before the work), not with the work. Or run it
    only in the same round where the outbox found messages.

### D3 – Category has no concurrency token – **Low**
- **Where:** `src/eShopMonolith.Infrastructure/Configurations/CategoryConfiguration.cs` (no `RowVersion`),
  `Application/Services/CategoryService.cs:66-80`, `Web/Mcp/Tools/CategoryTools.cs`
- **What:** two admins (or the admin and Claude through MCP) editing the same category: the last write wins without notice.
- **Fix:** give Category the same shadow `RowVersion` and `TrySetConcurrencyToken` pattern as Product. It is a small
  migration.

### D4 – Search uses `LIKE '%…%'` – **Low**
- **Where:** `CatalogService.cs:35`, `OrderAdminService.cs:26`, `Repositories/ReviewRepository.cs:22-24` (also over
  `Text`)
- **Why it matters:** these queries cannot use an index (full scans). That does not matter at this size. It matters
  for cost only because each scan keeps the database busy longer.
- **Fix:** none needed now. If it ever matters, use full-text search or a prefix match.

### D5 – Transient retries and client-side ids – **Low (note)**
- **Where:** `InfrastructureServiceCollectionExtensions.cs:80`, `Context/AppDbContext.cs:82-84`
- **What:** suppose a commit succeeds but the connection drops before the answer arrives. The retrying execution
  strategy then inserts again, gets a PK violation, and `IUnitOfWork` reports `CommonErrors.Duplicate` for a save that
  actually worked.
- **Fix:** accept it (rare), or use `SqlServerRetryingExecutionStrategy` with a verify-succeeded callback for checkout
  only.

---

## 4. Security

**What is good:**
- Antiforgery on every unsafe method (`Program.cs:35`), a strict CSP with no `unsafe-inline` (`Security/SecurityHeaders.cs:14-27`)
  and a test that keeps it that way, Secure/HttpOnly/Lax cookies (`AuthCookieExtensions.cs`), HSTS, and host filtering
  in Azure.
- Entra-only SQL, no storage keys, Key Vault through RBAC, a user-assigned managed identity, basic publishing
  credentials switched off.
- Rate limits on every anonymous auth form (`AccountController.cs:49-245`).
- The MCP key is compared in constant time on hashes, refused if shorter than 32 characters, and the admin it acts for
  must have 2FA enabled (`AdminLookup.cs:25`).
- The remember-device cookie is checked against the security stamp on every sign-in (`ShopSignInManager.cs`). Open
  redirects are guarded. Image types are detected from the bytes. The upload has a `RequestSizeLimit`.
- No secrets in the repo: the scan found only a fake App Insights key in a test. Bicep parameters hold object ids only.

### S1 – The MCP API key is a long-lived admin credential without a second factor – **Medium**
- **Where:** `src/eShopMonolith.Web/Mcp/McpApiKeyAuthenticationHandler.cs:38-70`, `Options/McpOptions.cs`, `infra/main.bicep:269-270`
- **What:** whoever holds the key is the admin for every tool, including `CancelOrder`, `UpdateProduct` and
  `CreateDiscount`. The key never expires, there is no rotation date, and it cannot be limited to read-only tools or to
  certain IP addresses. "The admin must have 2FA enabled" is a condition, not a second factor.
- **Why it matters:** the key sits in the Claude connector configuration and in Key Vault. A leak there gives admin
  writes with no code from the authenticator. Revoking it means changing Key Vault **and restarting the app**, because
  Key Vault is read once at startup (`KeyVaultExtensions.cs:18`).
- **Fix:**
  - Short term: two keys, `Mcp:ReadOnlyApiKey` for the `ReadOnly = true` tools and the write key. Write down a rotation
    routine in `azure-setup.md`, including the restart. Set `ReloadInterval` on the Key Vault provider, or read the
    key through `IOptionsMonitor`.
  - Long term: OAuth 2.1 as in the MCP authorization spec, with the existing Identity login and 2FA as the authorization
    server, so a token comes from a real 2FA sign-in.

### S2 – `/health/ready` is anonymous, has no rate limit, and wakes the database – **Medium**
- **Where:** `src/eShopMonolith.Web/Extensions/HealthCheckExtensions.cs:18,27`
- **What:** every hit runs `CanConnect` on SQL and a blob `Exists`. Anyone can call it in a loop and keep the database
  awake on the overage bill. A failure also tells whoever calls it which dependency is down.
- **Why it matters:** this is the cheapest way to cause cost. The catalog pages can do the same, but they are the
  product; this endpoint is not.
- **Fix:** require a header with a secret from Key Vault (the pipeline sends it), or `RequireHost`/`RequireAuthorization`.
  At least add a tight rate-limit policy (e.g. 6 per minute per IP).

### S3 – A password alone can enrol 2FA whenever the admin has none – **Low (documented trade-off)**
- **Where:** `Areas/Admin/Controllers/AdminControllerBase.cs:32-41`, `TwoFactorController.cs:16-57`, `AccountService.cs:184-200`
- **What:** the first enrolment, and the time after `ResetAuthenticator`, are "password only". Whoever has the password
  can then set up their own authenticator.
- **Why it matters:** this was decided (Phase 16, C1). Write it down as a risk: the Key Vault seed password is valid
  until the owner signs in for the first time.
- **Fix:** after a reset, require the old code or a recovery code before a new key is shown. After the first
  enrolment, remove `Seed--Admin--Password` from Key Vault (add this to the runbook).

### S4 – Login response time can reveal whether an e-mail is registered – **Low**
- **Where:** `src/eShopMonolith.Infrastructure/Services/AccountService.cs:45-47`
- **What:** an unknown e-mail returns at once. A known one runs the password hash (about 100 ms). The rate limit
  (10/min/IP) slows the attack but does not stop it.
- **Fix:** for an unknown user, run a dummy `PasswordHasher.VerifyHashedPassword` before returning.

### S5 – Accepted infrastructure trade-offs (already written down; listed for completeness) – **Low**
- `main.bicep:237-244`: SQL firewall `0.0.0.0` lets in all Azure tenants. Entra-only auth is what protects the database.
- `main.bicep:67,406-414`: the "Communication and Email Service Owner" role is broad (the only role that can send).
- `main.bicep:272-287`: Key Vault without purge protection and with public network access (fine for dev; not for prod).
- Data Protection keys: the App Service default (`/home`) is used, with no `ProtectKeysWith…`. The 30-day remember
  cookie and the auth cookies depend on those files. For prod, store the keys in Blob Storage and protect them with
  Key Vault.

---

## 5. Infrastructure & CI/CD

**What is good:**
- Bicep is declarative and the names are stable (`uniqueString`), so redeploys are idempotent. Role assignments have
  deterministic GUIDs.
- The app gets only the roles it needs, and the pipeline may assign only those roles (ABAC).
- There is a what-if preview, an exclusive environment lock, `--locked-mode` restore, and migrations run as a
  self-contained bundle.
- The SQL user script is idempotent and retries while a paused database resumes.
- The smoke test checks readiness, not just liveness.
- The Log Analytics daily cap (0.1 GB) keeps telemetry spend near zero. The sampler that drops parentless SQL spans
  keeps outbox polling out of App Insights.
- The SQL database in Bicep matches the portal: `BillOverUsage`, 1 max vCore, 10 GB, so no drift there.

### I1 – Auto-pause delay is 60 min – **High (cost)**
- **Where:** `infra/main.bicep:260`
- **What:** the database stays up (and billed at least 0.5 vCore) for 60 min after its last query.
- **Why it matters:** with `BillOverUsage` each wake costs at least 1,800 vCore-s. At 15 min it would cost 450.
  Together with D1, this makes 2–4× more wakes fit into the free amount.
- **Fix:** `autoPauseDelay: 15`. The serverless minimum is 15 min (check it for the free offer in your region).

### I2 – No budget or cost alert, while overage is now billed – **High (cost)**
- **Where:** `infra/main.bicep` (missing)
- **What:** before, the free limit paused the database (a hard limit). Now it bills, and nothing warns anyone.
- **Fix:** add a `Microsoft.Consumption/budgets` resource scoped to the resource group, with e.g. $5 and $20 thresholds
  e-mailing the owner. Alternatively set it once in the portal and write it in `azure-setup.md`. The pipeline identity
  may need "Cost Management Contributor" for the Bicep route. The owner grants it in a separate window, as usual.

### I3 – Every push to `main` wakes the database, docs-only pushes included – **High (cost)**
- **Where:** `azure-pipelines.yml:12-22` (no `paths` filter), `149-256`
- **What:** Deploy_Dev always runs: Bicep, migrations (connects even when nothing is pending), grant script, app
  restart (D2) and smoke test. Each run means at least 60 min of database time (I1). A day with 5 pushes costs about
  9,000 vCore-s, or 9% of the monthly free amount.
- **Fix:**
  - Add `paths: exclude: [docs/**, '*.md', CLAUDE.md]` to the trigger, or a condition that skips Deploy_Dev when only
    those changed.
  - Skip the grant script when the user exists (it already checks, but still connects). Running it only when the Bicep
    identity output changed would remove one connection.

### I4 – Bicep replaces all App Service settings on every deploy – **Medium (drift)**
- **Where:** `infra/main.bicep:129-188` (`siteConfig.appSettings`, `connectionStrings`)
- **What:** `siteConfig.appSettings` is the whole list. Any setting added in the portal (e.g. a temporary
  `Outbox__PollInterval`, `Logging__LogLevel__…`, an MCP or rate-limit override) is deleted silently by the next push.
- **Why it matters:** manual fixes in the portal disappear without notice. This is the same kind of drift as the SQL
  settings the owner already ran into.
- **Fix:** keep it as it is (Bicep owns the settings), but write in `azure-setup.md` that settings are changed only in
  Bicep. Optionally move them to a `Microsoft.Web/sites/config` `appsettings` child resource so they are visible as
  one block.

### I5 – Bicep is checked only at deploy time – **Medium**
- **Where:** `azure-pipelines.yml:42-147` (the Build stage has no Bicep step)
- **What:** a Bicep syntax or linter error shows up only in Deploy_Dev, after the merge to `main`.
- **Fix:** add `az bicep build --file infra/main.bicep` and `az bicep lint` to the Build stage. They need no Azure
  sign-in.

### I6 – Migrations run before the new app version, with no backup step and no expand/contract rule – **Medium**
- **Where:** `azure-pipelines.yml:209-221` then `233-240`
- **What:** the old app runs against the new schema until the deploy finishes. Today that is fine, because every
  migration only adds. A future rename or drop would break the running version, and there is no rollback (no `Down`
  run, no point-in-time-restore step).
- **Fix:** write an expand/contract rule in `ways-of-working.md` (add first, remove in a later release). Add an
  architecture or integration test that fails on `DropColumn`/`RenameColumn` in new migrations unless they are marked.

### I7 – The smoke test checks only readiness – **Low**
- **Where:** `azure-pipelines.yml:245-256`
- **What:** a broken view, a broken route or a broken MCP startup would still pass.
- **Fix:** also request `/` (expect 200) and `POST /mcp` without a key (expect 401 when enabled, 404 when not). Both
  are cheap, and `/` hits the database that is already awake.

### I8 – Docs drift: "auto-pause at the limit" – **Low**
- **Where:** `docs/azure-setup.md:13`, `docs/prompts/08-azure.md:17`
- **What:** both still describe the old `AutoPause` behaviour. Bicep now has `BillOverUsage`.
- **Fix:** update both, and say that the change cannot be undone (as written at `main.bicep:259`).

### Cost overview (dev, current settings)
| Resource | Expected | Risk |
|---|---|---|
| App Service F1 | $0 | none; B1 would turn D1 into 24/7 database time |
| Azure SQL serverless (free offer, overage billed) | $0 while awake < ~55 h/month | **D1, D2, I1, I3, S2** – each wake ≥ 60 min |
| Storage, Key Vault, ACS (Azure-managed domain) | cents | ACS bills per e-mail; registration and reset are rate-limited and throttled |
| Log Analytics / App Insights | ≤ free 5 GB (0.1 GB/day cap) | none |

---

## 6. Tests

**What is good:** about 448 tests: 88 Domain, 173 Application, 26 Architecture and 161 Integration
(SQL Server + Azurite through Testcontainers). Highlights:
- concurrency tests (outbox processors running in parallel, stock conflict);
- an MCP suite covering auth, rate limit, stale-token refusal, audit actor and "key never logged";
- CSP and Razor checks, and a migration check;
- the audit trail, 2FA and remember-device flows end to end.
The tests are named as sentences and assert behaviour, not implementation.

### T1 – The production startup path is not tested – **Medium**
- **Where:** `src/eShopMonolith.Web/Extensions/DatabaseStartupExtensions.cs:25-34`. Tests run as `Testing`
  (`tests/eShopMonolith.IntegrationTests/Infrastructure/EShopWebApplicationFactory.cs:48`), which skips it.
- **What:** two cases go unchecked: "a seeding failure is logged and the app still starts", and "seeding does not
  migrate".
- **Fix:** one test that runs the factory as `Production` against a database without migrations, then checks that
  `/health` returns 200 and the critical log entry was written.

### T2 – No test protects the database's idle time – **Medium**
- **Where:** none
- **What:** nothing fails if a change adds another startup or background query. D1 and D2 slipped in exactly this way.
- **Fix:** after the outbox fix (D1), add an integration test. Start the app, let the background services settle,
  listen to `Microsoft.Data.SqlClient` diagnostics for N poll intervals, and assert zero commands.

### T3 – Several Application services are tested only through integration tests – **Low**
- **Where:** no Application tests for `BasketService`, `CatalogService`, `OrderService`, `OrderAdminService`,
  `DiscountAdminService`, `ReviewModerationService`, `ReviewQueryService`. They are covered by
  `OrderingTests`, `DiscountTests`, `ReviewTests` and `CatalogPagesTests`.
- **Why it matters:** this is fine because of A2: SQL is the truth. The edge cases (basket line limit, quantity above
  stock, a stale discount token) are slower to cover there. Check that each has at least one integration test.

### T4 – No tests for the background loops – **Low**
- **Where:** `OutboxBackgroundService.cs`, `AuditRetentionService.cs`
- **What:** the processors are tested, but the loops are not: "an error in one round does not stop the loop", "the
  retention interval is respected", "it stops cleanly on shutdown".
- **Fix:** add these when the loops are reworked for D1 and D2. `FakeTimeProvider` makes them deterministic.

---

## 7. Performance & reliability

**What is good:**
- The catalog is one projection per page, with the category name and the rating in the same query, plus one discount
  query per page. There are no N+1 queries.
- Images are served with `immutable` and a one-year cache.
- Health checks are split correctly: `/health` is liveness with no dependencies, so a paused database never makes
  App Service restart the app.
- SQL has retry-on-failure and a 60 s connect timeout.
- Blob calls have retries and a timeout.
- Sends in the outbox are bounded by the lease.

**What `/health/ready` checks:** `AddDbContextCheck<AppDbContext>` (opens a connection, `CanConnectAsync`) and
`BlobStorageHealthCheck` (`container.ExistsAsync`; a missing container counts as healthy). It does **not** check Key
Vault (read only at startup), e-mail (ACS) or the outbox backlog.

### P1 – No caching for anonymous catalog pages – **Medium (cost)**
- **Where:** `src/eShopMonolith.Web/Controllers/HomeController.cs`, `ProductsController.cs`; `CatalogService.cs:22-70`
- **What:** each anonymous home page view runs about 4 queries (count, page, discounts, categories), and so does each
  crawler request.
- **Fix:** output caching for anonymous GETs of `/` and `/Products/Details/{id}`, for 60–300 s, varying by query, and
  only when signed out (the basket badge differs per user). Clear it from the admin product, category and discount
  services if needed. This does not stop the first wake-up, but it shortens how long a crawl keeps the database busy.

### P2 – Each image request needs a database lookup – **Low**
- **Where:** `src/eShopMonolith.Application/Services/ProductImageService.cs:87-93`; `Web/Controllers/ImagesController.cs:18-39`
- **What:** each image costs one SQL query and one blob download. The browser cache hides this for repeat visitors,
  but a crawler without a cache still causes it.
- **Fix:** use a small in-memory cache of `(productId, imageId) → (blobName, isActive)` with a short TTL. Exclude
  `/images` from tracing (`ObservabilityExtensions.cs:81-89`) to save telemetry.

### P3 – Badges add queries to every page – **Low**
- **Where:** `ViewComponents/BasketBadgeViewComponent.cs:13`, `Areas/Admin/ViewComponents/*.cs`
- **What:** one extra query per customer page, and two per admin page. They are cheap, so this is just a note.
- **Fix:** none needed. Cache them per request if the layout ever renders them twice.

### P4 – Outbox e-mails wait while the F1 app sleeps – **Low (documented)**
- **Where:** `infra/main.bicep:119`
- **What:** an order e-mail waits until the next request wakes the app. This is accepted for dev. With the signal from
  D1 it does not change: the order is written by a request, so the signal arrives at the same moment.

---

## Prioritised action list (top 10)

### Quick wins (< 1 h each)
1. **`autoPauseDelay: 15`** (`infra/main.bicep:260`), and fix the docs drift in `azure-setup.md:13` and
   `08-azure.md:17` in the same change. *(I1, I8)*
2. **Add a budget alert** on `rg-eshopmonolith` ($5 / $20 thresholds), in Bicep or in the portal plus the runbook. *(I2)*
3. **Skip Deploy_Dev for docs-only pushes** (`paths` exclude on the trigger). *(I3)*
4. **Protect `/health/ready`** with a secret header that the pipeline sends, or at least a tight rate limit. *(S2)*
5. **Add `az bicep build` and `az bicep lint` to the Build stage.** *(I5)*

### Medium (half a day to two days)
6. **Outbox: signal plus a slow fallback poll** (or back-off after empty rounds), with an "idle app runs no SQL" test.
   *(D1, T2, T4)*
7. **Take seeding out of app startup** (pipeline step or `--seed-only`), and **start retention with the timer**, not
   with the work. *(D2, T1)*
8. **MCP: split read-only and write keys, add a rotation runbook, reload the key without a restart.** *(S1)*
9. **Category `RowVersion`, plus output caching for anonymous catalog pages.** *(D3, P1)*

### Larger refactor
10. **Split `AccountService` and move account rules to Application** behind a small Identity gateway. Add integration
    tests for the query-heavy services that now have only fake-based tests. *(A1, C1, A2, T3)*
