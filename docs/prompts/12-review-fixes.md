# Phase 12 – Fixes from the independent review

Read [`docs/OVERVIEW.md`](../OVERVIEW.md) first. Phases 1–11 are done. An independent review (2026-11-12) found no
critical security hole, but a few things that are wrong or weaker than the docs claim. This phase fixes them in
**six parts (A–F)**. Each part is small enough for one session and one commit, and the app works after every part.

## Today's state (measured during the review)
- Build: 0 warnings. Tests: 99 domain, 176 application, 26 architecture, 119 integration – all green, the integration
  tests twice. `dotnet list package --vulnerable --include-transitive`: nothing.
- **Guid v7 is not time-ordered in SQL Server.** SQL Server compares a `uniqueidentifier` by its *last* 6 bytes first;
  in a v7 GUID those are random. Checked with `SqlGuid` (same order as SQL Server): .NET order = creation order, SQL
  Server order ≠ creation order. So `Entity.cs` ("keeps the clustered index from fragmenting") and `architecture.md`
  ("default order is by Id (creation order)") are wrong, and basket lines are shown in random order.
- **PRs are not validated.** For Azure Repos Git the YAML `pr:` block is ignored (it works only for GitHub/Bitbucket);
  a build-validation *branch policy* is needed. `az repos policy list` for project `E` returns `[]`.
- **The smoke test checks liveness only.** `/health` runs no check, so a deployment with a broken database
  connection passes. `/health/ready` is used nowhere.
- **Outbox**: the due-messages query takes no lock (two instances send the same e-mail twice), and sent messages –
  with the e-mail address in the payload – are never deleted.
- **Forwarded headers**: not configured in code. Phase 11 noted that in Azure every "per IP" limit may be one shared
  bucket; App Service on Linux may set `ASPNETCORE_FORWARDEDHEADERS_ENABLED` itself. **Not measured yet** – Part D
  measures it first.
- Smaller items: missing CHECK constraints and an index, a few domain edge cases, duplicated rules, file-organisation
  exceptions, stale doc sentences, a few missing tests (list in parts E and F).

## Order and why
| Part | Topic | Why in this place |
|---|---|---|
| A | CI/CD safety | Protects every later part: nothing reaches `main` or Azure without a green build and a real health check. |
| B | Ids that SQL Server can order | Changes `Entity`, the base of everything – better done before the other code changes. |
| C | Outbox: claim + retention | The only real reliability bug; needs a migration. |
| D | Web hardening | Forwarded headers, cookies, hosts, credentials – measured in Azure first. |
| E | Data and domain correctness | Small fixes, one migration. |
| F | Code quality, tests, docs | Clean-up once the behaviour is final. |

---

## Part A – CI/CD safety

| # | Question | Proposal | Why |
|---|---|---|---|
| A1 | PR validation | **Owner** adds two branch policies on `main` (exact commands below): build validation with `azure-pipelines.yml` (blocking) and "require a pull request" (minimum 1 reviewer, the author's own vote counts). The `pr:` block is removed from the YAML with a comment saying why, README and `ways-of-working.md` are corrected. | A policy is the only thing Azure Repos uses for PR builds. "1 reviewer, own vote counts" forces the PR route (so the build runs before the merge) without needing a second person. |
| A2 | Smoke test | Ask `/health/ready` instead of `/health` (database + blob). Same retry loop (20 × 15 s), because a paused serverless SQL needs up to a minute. | Liveness proves only that the process runs; readiness proves that the new version can reach its data. |
| A3 | App Service health check | `healthCheckPath: '/health'` (liveness) in Bicep, **only if** F1 supports it (verify in the docs before; otherwise skip and note it). | The platform restarts a hung instance. Liveness, not readiness: a SQL pause must not make App Service restart a healthy app. |
| A4 | ARR affinity | `clientAffinityEnabled: false`. | The app is stateless; the affinity cookie only pins clients to one instance. |
| A5 | Bicep preview | A `az deployment group what-if` step before `create`, output in the log (not blocking). | You see what a deployment changes before it changes it. |
| A6 | Parallel deployments | **Owner** adds the *Exclusive lock* check to the environment `eshopmonolith-dev` (Azure DevOps UI). | Two quick pushes must not run migrations and deploys at the same time. |

Owner commands for A1 (separate PowerShell window; ids from the two first commands):
```powershell
az repos show --repository eShopMonolith --org https://dev.azure.com/viktorvasilevski2 --project E --query id -o tsv
az pipelines show --name eShopMonolith --org https://dev.azure.com/viktorvasilevski2 --project E --query id -o tsv
az repos policy build create --org https://dev.azure.com/viktorvasilevski2 --project E `
  --repository-id <repoId> --branch main --build-definition-id <pipelineId> `
  --blocking true --enabled true --queue-on-source-update-only false --manual-queue-only false `
  --display-name "Build" --valid-duration 0
az repos policy approver-count create --org https://dev.azure.com/viktorvasilevski2 --project E `
  --repository-id <repoId> --branch main --blocking true --enabled true `
  --minimum-approver-count 1 --creator-vote-counts true --allow-downvotes false --reset-on-source-push false
```
Cost: $0. From then on the owner works on a branch and merges through a PR.

## Part B – Ids that SQL Server can order

| # | Question | Proposal | Why |
|---|---|---|---|
| B1 | Which id | **(a) recommended:** a small Domain helper `SequentialGuid.New()` that puts the timestamp (and a counter for ids in the same millisecond) into the bytes SQL Server compares first – the same layout as `NEWSEQUENTIALID()` / EF Core's `SequentialGuidValueGenerator`. `Entity.Id` uses it. **(b)** keep v7, correct the comment and the docs, and order by `CreatedAtUtc` wherever creation order matters. | (a) makes the existing sentences true: new rows go to the end of the clustered index and "order by Id" is creation order. (b) is less code; at this shop's size fragmentation does not matter, but then the "textbook" claim must go. Your choice – it is a learning decision. |
| B2 | Existing rows | No data migration: existing ids stay valid. | Only the order of old rows among themselves stays random. |
| B3 | .NET-side ordering | `PriceCalculator`'s tie-break uses `CreatedAtUtc`, then `Id`, instead of relying on the GUID's .NET order. | With (a) the .NET order of the new GUIDs is no longer time order (the bytes moved); `CreatedAtUtc` is unambiguous in both worlds. |
| B4 | Tests | Domain test: 1,000 ids sorted with `SqlGuid` equal creation order. Integration test: basket lines come back in the order they were added. | Prove the claim with the same comparison SQL Server uses. |
| B5 | Docs | `Entity.cs`, `architecture.md` §3 and §4. | |

## Part C – Outbox: claim and retention

| # | Question | Proposal | Why |
|---|---|---|---|
| C1 | Two instances | **Claim before send:** new nullable column `LockedUntilUtc`. `IOutboxRepository.ClaimDueAsync(now, max, lease)` sets `LockedUntilUtc = now + 2 min` on due, unlocked rows in one `UPDATE … WITH (READPAST, UPDLOCK, ROWLOCK)` and returns them (Infrastructure, raw SQL with parameters). A row is due only when `LockedUntilUtc IS NULL OR < now`. | Only one instance gets a message. The lease means a crashed instance's messages are retried after 2 minutes – no stuck rows. |
| C2 | Save after each message | Save the state after **each** send (not once per batch). | A crash or shutdown in the middle of a batch then repeats at most one e-mail, not the whole batch. This also fixes the cancellation case (sent messages were not saved when shutdown cancelled the round). |
| C3 | Retention | The background service deletes sent messages older than `Outbox:RetentionDays` (default **30**) and given-up ones older than 90 days, at most once an hour, in batches (`ExecuteDeleteAsync`). | The payload holds the e-mail address: keep it only as long as it is useful (data minimisation). The table stops growing. |
| C4 | Index | The filtered index `IX_OutboxMessages_Due` gets `LockedUntilUtc` as an included column; a second index on `SentAtUtc` for retention. | Both queries stay index seeks. |
| C5 | Tests | Integration: two processors in parallel on the same due messages → every message sent exactly once; retention deletes only old, finished rows. Application: save after each message. | |

Migration: `AddOutboxLease`.

## Part D – Web hardening

| # | Question | Proposal | Why |
|---|---|---|---|
| D1 | Measure first | One temporary log line (Debug, removed again in this part) or a check in the Azure log stream: what are `RemoteIpAddress` and `Request.Scheme` in App Service? The result goes into the Status section. | Phase 11 and the review disagree; the fix depends on the answer. |
| D2 | Forwarded headers | Explicit `UseForwardedHeaders` as the **first** middleware, switched on by setting `ForwardedHeaders:Enabled` (true only in Azure via Bicep): `XForwardedFor | XForwardedProto`, `ForwardLimit = 1`, known networks cleared (App Service's front-end addresses are not published). | Per-IP limits and HTTPS detection must not depend on an undocumented platform default. `ForwardLimit = 1` takes only the address the platform's front end appended, so a client cannot fake its IP with its own header. |
| D3 | Cookies | `CookieSecurePolicy.Always` outside Development (auth, anti-forgery, TempData). | The cookie is never sent over plain HTTP, whatever a proxy does. |
| D4 | Allowed hosts | Bicep sets `AllowedHosts` to the app's host name. | Host filtering: requests with a foreign `Host` header are refused. |
| D5 | Credentials | One helper in Infrastructure: `AZURE_CLIENT_ID` set → `ManagedIdentityCredential(clientId)`, otherwise `DefaultAzureCredential` (local `az login`). Used for Key Vault, Blob, e-mail and Azure Monitor. | Microsoft's production guidance: no probing of the credential chain, faster cold start, no chance of picking another credential. |
| D6 | Status page | `HttpStatus(code)` accepts only 400–599; anything else → 404. | Nobody can produce fake 500s in the logs with `?code=500`. |
| D7 | Blocked customer | `SecurityStampValidatorOptions.ValidationInterval` 5 minutes (instead of 30). | A blocked customer loses access within 5 minutes; costs one small query per user every 5 minutes. |

Out of this part (own phase if you want it): **two-factor authentication for the admin** (TOTP, enrolment page,
recovery codes) – too large to hide in a fix phase.

## Part E – Data and domain correctness

| # | Question | Proposal | Why |
|---|---|---|---|
| E1 | CHECK constraints | `Products.Stock >= 0`, `Products.Price > 0`, `OrderLines.Quantity BETWEEN 1 AND 99`, `OrderLines.UnitPrice > 0`. | Same rule as `BasketItems`/`Reviews`: the database keeps the domain's invariants true even for hand-written SQL. |
| E2 | Index | `Orders(CreatedAtUtc)`. | The admin list and `ListOrders` sort and filter by it. |
| E3 | `Order.Place` | Check every item for a null product **before** `DistinctBy`; remove the `null!` in the first overload (or the overload itself, if only tests use it). | A `DomainException` with a clear code instead of a `NullReferenceException`. |
| E4 | `Subtotal` / `DiscountTotal` | Throw `InvalidOperationException` when the lines are not loaded (like `Cancel`), or store the subtotal – **recommended: throw**. | Today an order loaded without lines silently reports a negative discount. |
| E5 | Account deletion race | The open-order check moves inside the transaction; an open order found there returns `OrderErrors.HasOpenOrders` instead of throwing. | Same answer whether the order came a second before or during the deletion. |
| E6 | Customer details | `CustomerAdminService.GetAsync` returns the latest 20 orders and 20 reviews plus the totals (the totals are already in the summary). | No unbounded list on an admin page. |
| E7 | Sequence permission | **Owner** checks once that a checkout works in Azure (`NEXT VALUE FOR` needs `UPDATE` on the sequence; the app has `db_datareader` + `db_datawriter`). Only if it fails: `GRANT UPDATE ON SEQUENCE::OrderNumbers` in `grant-sql-access.cs`. | Not verified in the review; maybe nothing to do. |

Migration: `AddChecksAndOrderDateIndex`.

## Part F – Code quality, tests, docs

| # | Topic | Proposal |
|---|---|---|
| F1 | One rule for "active discount" | A static `Expression<Func<Discount, bool>> Discount.ActiveAt(DateTime)` in the Domain (`System.Linq.Expressions` is part of .NET), used by `ProductPricing`, the admin list filter and – compiled – by `IsActiveAt`. The status projection stays in the service with a comment pointing to it. |
| F2 | Concurrency token | `TrySetConcurrencyToken` once, in the `Repository<T>` base (protected helper); the three repositories call it. |
| F3 | Shared projection | `MyReviewResponse` projection in one place (`ReviewProjections`, like `OrderProjections`). |
| F4 | One type per file | `RedirectToLocal` → `Extensions/ControllerExtensions.cs`; `Result<T>` → `ResultOfT.cs`; `ShopMetrics.OutboxOutcomes` / `ChangedBy` → own files in `Diagnostics/`. |
| F5 | Missing tests | Integration: POST without an anti-forgery token → 400; `returnUrl=https://evil.example` → local fallback; `HasPendingModelChanges()` is false (no migration forgotten). Application: `BasketService`, `OrderAdminService`. |
| F6 | `testing.md` | One paragraph: fakes run LINQ in memory (case-sensitive `Contains`, nulls throw), so SQL behaviour is proven only by integration tests. |
| F7 | Supply chain | `nuget.config` with `<clear/>`, nuget.org only and `packageSourceMapping` for `*`. |
| F8 | Docs | `architecture.md` §4 (all value objects; RowVersion on Product, Review, Order, Discount), `DomainException.cs` example code, README pipeline sentence. |

---

## Out of scope
- Two-factor authentication for the admin (own phase).
- Deployment slots, zero-downtime migrations, private endpoints – need a paid plan; noted as known limits of dev.
- Dependabot/Renovate (not built into Azure Repos).
- .NET 11 / xunit v3 upgrades (.NET 10 is LTS).

## Done when
- Each part: 0 warnings, all tests green, integration tests twice, docs and this Status updated, a summary for the owner.
- A: a PR to `main` runs the build and cannot be merged when it fails; a deployment with a broken database fails the
  smoke test.
- B: the `SqlGuid` test proves creation order (or, with B1 (b), no doc claims it any more).
- C: two parallel processors never send one message twice; old sent messages are deleted.
- D: the measured `RemoteIpAddress`/`Scheme` in Azure is recorded; per-IP limits use the client's address.
- E, F: every item done or recorded as skipped with the reason.

## Status
- 2026-11-12: plan written, waiting for approval. Open decisions: **B1 (a/b)**, E4 (throw is recommended), A3 (only if F1 supports it).
- 2026-11-12: **Part A done in code** (owner steps A1 and A6 still open):
  - A1: `pr:` block removed from `azure-pipelines.yml` with a comment why; README, `ways-of-working.md` corrected;
    the owner commands are in `azure-setup.md` (step 7). **Owner:** run them, then check `az repos policy list`.
  - A2: smoke test asks `/health/ready` (20 × 15 s, `curl --max-time 60` per attempt).
  - A3: Microsoft Learn ("Monitor App Service instances", Limitations): Free/Shared *can* enable Health check, but only
    for metrics/alerts – no scale-out, so no instance is ever replaced. In addition the ping every minute would keep
    the F1 app awake and, through the outbox polling, the serverless database (it would no longer auto-pause and use
    up the free vCore-seconds). So `healthCheckPath: '/health'` is set **only when the plan is not F1/D1**
    (`isFreeTier`, like `alwaysOn`); on today's F1 it stays off.
  - A4: `clientAffinityEnabled: false`.
  - A5: step *Preview infrastructure changes (what-if)* before the Bicep deployment, `continueOnError: true`.
  - A6: **Owner:** add the *Exclusive lock* check to environment `eshopmonolith-dev` (`azure-setup.md`, step 6).
  - Checked: `az bicep build` without warnings. The pipeline itself is proven only by the first run (what-if output,
    smoke test against `/health/ready`).
- 2026-11-12: Part A merged (PR 2); owner added both branch policies and the Exclusive lock; run 291 on `main`
  (what-if, deploy, smoke test `/health/ready`) green.
- 2026-11-12: **Decision B1 = (a).** Branch names from now on: `type/what-it-changes` (`ways-of-working.md` §4).
- 2026-11-12: **Part B done** (branch `fix/sql-sequential-ids`):
  - `Domain/Primitives/SequentialGuid`: time (ms, big-endian) in bytes 10–15, a counter for the same millisecond in
    bytes 8–9 (never goes back, also when the clock does), random bytes 0–7. `Entity.Id` uses it.
  - **Differs from B3:** the tie-break in `PriceCalculator` uses `SequentialGuid.CreationOrder` (compares like SQL
    Server) instead of `CreatedAtUtc` – `CreatedAtUtc` is empty until a discount is saved, so in memory it would not
    decide anything. The Application tests' `FakeRepository` orders by the same comparer, like SQL Server.
  - Tests: `SequentialGuidTests` (10,000 ids sorted with `SqlGuid` = creation order; unique in parallel; the comparer
    agrees with `SqlGuid`; a v7 GUID is *not* in creation order for SQL Server); `EntityTests` updated; integration
    `The_basket_shows_its_lines_in_the_order_they_were_added` – checked that it **fails 3 of 3 runs with
    `Guid.CreateVersion7()`** and passes with `SequentialGuid`.
  - No migration: the column stays `uniqueidentifier`; existing ids stay valid (only old rows keep a random order
    among themselves). `ProductImage.ImageId` stays v7 – it is not a key.
  - Docs: `Entity.cs`, `AppDbContext` comment, `architecture.md` §3 and §4.
  - Build 0 warnings; 26 + 103 + 176 unit tests, 120 integration tests twice – green.
- 2026-11-12: Part B merged (PR 3), run 293 on `main` green.
- 2026-11-12: **Part C done** (branch `fix/outbox-claim-and-retention`):
  - C1: `OutboxMessage.LockedUntilUtc` + `IsDueAt` / `Claim` in the entity (released by `MarkSent` / `MarkFailed`).
    `IOutboxRepository.ClaimDueAsync` = one `UPDATE` over a `TOP (n) … ORDER BY` CTE with `UPDLOCK, READPAST, ROWLOCK`
    and `OUTPUT inserted.*` (`FromSqlRaw`, tracked). Lease: `OutboxProcessor.Lease` = 2 minutes (a constant, not a
    setting – nothing to tune per environment).
  - C2: saved after each message (`CancellationToken.None`); a failed save is logged per message.
  - C3: `IOutboxProcessor.DeleteFinishedAsync` (Application decides the cut-off with `TimeProvider`),
    `IOutboxRepository.DeleteFinishedAsync` (`ExecuteDeleteAsync`, 500 per statement). Settings `Outbox:SentRetention`
    (30 d), `Outbox:FailedRetention` (90 d), `Outbox:RetentionInterval` (1 h), validated on start. Called by
    `OutboxBackgroundService` after a round, the first time right after start.
  - C4: `IX_OutboxMessages_Due` includes `LockedUntilUtc`; new filtered `IX_OutboxMessages_Sent`, `_Failed`.
    Migration `AddOutboxLease` – additive only (nullable column, indexes), so the old app version keeps working while
    the pipeline deploys.
  - C5: Domain (claim, release, given up never due), Application (save per message, a claimed message is skipped until
    the lease runs out, retention keeps waiting ones), integration `OutboxTests` (4 processors + the background service
    in parallel → every message sent exactly once – checked that it **fails 3 of 3 runs with the old unlocked
    `SELECT`**; retention deletes only old finished rows).
  - Build 0 warnings; 26 + 106 + 179 unit tests, 122 integration tests twice – green.
- 2026-11-12: Part C merged (PR 4), run 295 on `main` green (migration `AddOutboxLease` applied in Azure).
- 2026-11-12: **Part D done** (branch `feature/web-hardening`):
  - D1 measured from outside, without a code change: `GET /Account/Login` in Azure returns
    `Strict-Transport-Security` – `UseHsts` sends it only when the app sees https, so App Service on Linux already
    runs the forwarded-headers middleware (`ASPNETCORE_FORWARDEDHEADERS_ENABLED`). Phase 11's "one shared bucket" was
    not true. Also measured: the anti-forgery cookie had **no `Secure` flag**.
  - **D2 differs from the plan:** no `UseForwardedHeaders` in code – with the platform's middleware the header would be
    read twice and the second pass would take the client's own value. Instead `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true`
    in Bicep (explicit, same middleware) and an integration test with the same setting: per-client limits, and a fake
    address in front of the real one does not help. Checked that it **fails without the setting** (one shared bucket).
  - D3: `AddShopCookies` – sign-in, anti-forgery, TempData `Secure` outside Development; the test clients now use
    `https://localhost` (and prove it: an http client would lose its cookies).
  - D4: `AllowedHosts` = `<app>.azurewebsites.net` (Bicep). A custom domain must be added there.
  - D5: `AzureCredentialExtensions.CreateAzureCredential` for Key Vault, Blob, e-mail, Azure Monitor.
  - **D6 differs from the plan:** instead of "only 400–599" (500 is in that range, so it would not stop fake 500s) the
    status page answers 404 unless the status-code-pages middleware re-executed it (`IStatusCodeReExecuteFeature`).
  - D7: security stamp every 5 minutes (`SecurityStampInterval`), tested through the options.
  - Found while testing: a POST without a valid anti-forgery token is refused before the rate limiter (does not count).
  - Build 0 warnings; 26 + 106 + 179 unit tests, 126 integration tests twice – green; `az bicep build` OK.
  - **After the deploy, owner check** (or I do it read-only): `curl -I` the login page → every `Set-Cookie` has
    `secure`; a request with another `Host` header → 400.
- 2026-11-12: Part D merged (PR 5); checked in Azure with `curl`: the anti-forgery and TempData cookies are `secure`,
  `/Home/HttpStatus?code=500` → 404, `/health/ready` → 200. A foreign `Host` header gets 404 from App Service's front
  end before it reaches the app, so `AllowedHosts` is a second line of defence that cannot be seen from outside.
  Also merged: PR 6 (`ci/show-branch-in-run-name`) – the run name shows the source branch, and it is a build tag.
- 2026-11-12: **Part E done** (branch `fix/data-and-domain-checks`):
  - E1: CHECK constraints `CK_Products_Stock`, `CK_Products_Price`, `CK_OrderLines_Quantity`, `CK_OrderLines_UnitPrice`
    (also `ListUnitPrice > 0`). E2: `IX_Orders_CreatedAtUtc`. Migration `AddChecksAndOrderDateIndex`.
  - E3: `Order.Place` checks for a missing product first (`Order.LineInvalid`); the overload without prices is gone –
    only the domain tests used it, they build `PriceQuote.Regular` themselves now.
  - E4: `Subtotal` / `DiscountTotal` throw `InvalidOperationException` on an order loaded without its lines.
  - E5: account deletion checks for open orders **inside** the transaction, now `Serializable` (key-range lock on the
    customer's orders), and returns `OrderErrors.HasOpenOrders` instead of throwing.
  - E6: customer details show the newest 20 orders and reviews (`CustomerDetailsResponse.LatestCount`), with "the
    newest 20 of N" on the admin page.
  - E7 (owner): **not checked yet** – place one order in Azure; if the checkout works, the sequence permission is fine.
  - Tests: domain (missing product, subtotal without lines), Application `CustomerAdminServiceTests` (newest 20, "has
    more"), integration: hand-written SQL that breaks stock or price is refused by the database.
  - Build 0 warnings; 26 + 108 + 181 unit tests, 128 integration tests twice – green.
- 2026-11-12: Part E merged (PR 7).
- 2026-11-12: **Part F done** (branch `refactor/review-cleanup`) – **Phase 12 complete**:
  - **F1 skipped, with the reason:** one `Expression` for "active discount" in the Domain would need an expression
    combinator, because `IRepository.GetAsync` takes one filter and `ProductPricing` adds the product/category part –
    more machinery than the duplication it removes. The three copies (`Discount.GetStatus`, the admin list filter,
    `ProductPricing`) stay, each covered by tests (`DiscountTests`, `ProductPricingTests`, integration `DiscountTests`).
  - F2: `Repository.TrySetRowVersion` once; Product, Review and Discount repositories call it.
  - F3: `ReviewProjections.Mine` used by `ReviewService` and `CustomerAdminService`.
  - F4: `ControllerExtensions.RedirectToLocal`, `ResultOfT.cs`, `OutboxOutcomes`, `OrderChangedBy` – each in its file.
  - F5: integration tests: POST without an anti-forgery token → 400 and no sign-in; `returnUrl` to another site
    (`https://`, `//`, `/\`) → the local fallback; `HasPendingModelChanges()` is false. **Not added:** Application tests
    for `BasketService` and `OrderAdminService` – their behaviour is covered by the integration tests (`OrderingTests`,
    `OrderEmailTests`); left for later.
  - F6: `testing.md` – what the in-memory fakes cannot prove.
  - F7: `nuget.config` with `<clear/>` and package source mapping (nuget.org only); `--locked-mode` restore unchanged.
  - F8: `architecture.md` §4 (all value objects, RowVersion on four entities), `DomainException` example, OVERVIEW roadmap.
  - Build 0 warnings; all unit tests, integration tests twice – green (numbers in the PR summary).
