# Phase 13 – Fixes from the second independent review

Read [`docs/OVERVIEW.md`](../OVERVIEW.md) first. Phases 1–12 are done. A second independent review (2026-11-12) found
no critical security hole, but one real crash, a few weaker guarantees than the docs claim and some stale doc
sentences. This phase fixes items 1–6 of that review's priority list in **six parts (A–F)**, one branch
(`fix/second-review-findings`), **one commit per part**; the app works after every commit.

## Today's state (measured during the review)
- Build 0 warnings (also `--no-incremental`); tests 108 domain, 181 application, 26 architecture, 133 integration –
  green, the integration tests twice. No vulnerable packages.
- `PagedRequest.Skip = (Page - 1) * PageSize` has no upper bound for `Page`: `/?page=2147483647` overflows to a
  negative `OFFSET` (unchecked: −24) → SQL error → 500, from an anonymous URL.
- `OrderingTests.Two_customers_racing_for_the_last_unit_only_one_wins` also accepts "the loser saw the empty stock",
  so it does not always exercise the `RowVersion` conflict it is meant to prove.
- The outbox lease (2 min) covers a whole batch of 20 sends; a slow e-mail service can outlive it, and another
  instance may then send the same e-mail. The drain loop reuses one `DbContext` for many rounds (stale tracked rows).
- Pay on delivery + no e-mail confirmation: anyone can place many orders that take the stock (and send e-mails).
- `global.json` pins SDK `10.0.100`; the pipeline installs exactly that, locally `10.0.404` runs.
- E7 of Phase 12 (permission for `NEXT VALUE FOR`) still unverified; a Bicep comment understates the SQL firewall
  rule; a few doc sentences are wrong.

## Parts
| Part | Topic | Commit |
|---|---|---|
| A | Page number cannot overflow | `Bound the page number so paging cannot overflow` |
| B | Deterministic stock concurrency test | `Prove the stock conflict with a deterministic test` |
| C | Outbox: never send past the lease | `Keep outbox sends inside their lease` |
| D | Limit open orders per customer | `Limit how many open orders a customer can have` |
| E | Current SDK in CI | `Pin the current .NET SDK patch` |
| F | Sequence permission, firewall comment, docs | `Grant the order number sequence and correct the docs` |

## Part A – Page number
| # | Question | Proposal | Why |
|---|---|---|---|
| A1 | Bound | `PagedRequest.MaxPage = 100_000`; `Page` is clamped to 1…`MaxPage`, like `PageSize` is clamped today. | 100,000 × 100 rows = 10 M < `int.MaxValue`: `Skip` can never overflow. Clamping (not rejecting) is the existing rule for paging. |
| A2 | Tests | Application: `Page = int.MaxValue` → `Skip` positive. Integration: `GET /?page=2147483647` → 200, empty page. | The integration test proves the 500 is gone end to end. |

## Part B – Stock concurrency, deterministic
| # | Question | Proposal | Why |
|---|---|---|---|
| B1 | Test | Integration test: two scopes load the same product, both call `DecreaseStock(1)`, both save → the first succeeds, the second gets `CommonErrors.ConcurrencyConflict`. | Only a change to the owned `Stock` happens; the `RowVersion` check depends on `AuditInterceptor` marking the owner modified. This proves it every run, not only when the timing is right. |
| B2 | Old test | Stays (it proves the whole checkout), comment says what B1 adds. | |

## Part C – Outbox sends inside their lease
| # | Question | Proposal | Why |
|---|---|---|---|
| C1 | Rule | Each send gets a timeout (`OutboxProcessor.SendTimeout` = 30 s). Before a send the processor checks the remaining lease; if it is shorter than `SendTimeout`, it stops the round (the rest is claimed again later). | "Never start a send that may outlive the lease": then no other instance can claim a message while it is being sent – whatever the e-mail service does. |
| C2 | Batch size | 20 → **5**. | 5 × 30 s < 2 min: normally a whole batch fits; C1 is the guarantee, this keeps it from triggering. |
| C3 | Fresh context | A new DI scope per `ProcessDueAsync` call in `OutboxBackgroundService` (also inside the drain loop). | No tracked row from an earlier round can hide the database's current values (`FromSqlRaw` returns the tracked instance). |
| C4 | Tests | Application: lease almost over → nothing sent, message stays claimed; a send that hangs is cancelled after `SendTimeout` and counted as a failed attempt. Existing integration "exactly once" test stays. | |

## Part D – Abuse of pay on delivery (decision)
| # | Question | Proposal | Why |
|---|---|---|---|
| D1 | What | **(a) recommended:** at most `Order.MaxOpenOrdersPerCustomer` = 3 orders in status *Placed* per customer; a 4th checkout returns `OrderErrors.TooManyOpenOrders`. **(b)** e-mail confirmation before the first order – own phase (token e-mail, confirm page, resend, tests). | (a) is small and stops the cheap attack (many fake orders that block the stock). (b) also stops e-mails to strangers' addresses but is a feature of its own. |
| D2 | Where | Checked in `CheckoutService` (needs a count from the database) before `Order.Place`; the limit is a constant of `Order`. | A rule over many orders needs the database, like "category name is unique". |
| D3 | Tests | Application (4th order refused), integration through the checkout page. | |

## Part E – SDK
| # | Question | Proposal | Why |
|---|---|---|---|
| E1 | Version | `global.json` → `10.0.404`, `rollForward: latestPatch`. | CI and the local machine build with the same compiler and analyzers; `10.0.100` has a year of missing fixes. |
| E2 | Check | Build locally with 0 warnings; the PR build proves the pipeline. | |

## Part F – Sequence, firewall comment, docs
| # | Question | Proposal | Why |
|---|---|---|---|
| F1 | Sequence | `grant-sql-access.cs` also runs `GRANT UPDATE ON OBJECT::dbo.OrderNumbers` (idempotent). | `NEXT VALUE FOR` needs `UPDATE` on the sequence; whether `db_datawriter` covers it was never checked (E7). An explicit grant on one object is least privilege and harmless if already covered. Runs in the pipeline like today. |
| F2 | Firewall comment | `main.bicep`: "Allow Azure services" means resources of **any** Azure tenant can reach the endpoint; Entra-only auth is the protection. Same sentence in `azure-setup.md` if it says otherwise. | The comment must not promise more than the rule does. |
| F3 | Docs | `OVERVIEW.md` roadmap 10 (audit trail postponed); `architecture.md` §1 (Web uses `AppDbContext` for the health check and `AppClaimTypes`); `testing.md` broken Helpers table; README solution layout (`Discount`, `OutboxMessage`); `main.bicep` dead `D1` check; MCP product descriptions "greater than zero". | |

## Out of scope
- E-mail confirmation (D1 b), 2FA for the admin, audit trail – each its own phase.
- `/health/ready` throttling, rollback after a failed smoke test, `:latest` test images, xunit v3 – later.

## Done when
- Each commit: 0 warnings, all tests green, integration tests twice, this Status updated.
- No push: the owner pushes the branch and opens the PR.

## Status
- 2026-11-12: plan written, waiting for approval. Open decision: **D1 (a/b)**.
- 2026-11-12: **approved**; decision **D1 = (a)** (at most 3 open orders per customer). The owner asked for the
  commits on the branch (one per part); no push.
- 2026-11-12: **Part A done.** `PagedRequest.MaxPage = 100_000`, `Page` clamped. Tests: Application (clamp, `Skip`
  for `int.MaxValue` page and size), integration `A_huge_page_number_shows_an_empty_page_instead_of_an_error` (shop
  and admin list) – checked that both **fail without the fix** (500: negative `OFFSET`). Build 0 warnings; 26 + 108 +
  184 unit tests, 135 integration tests twice – green.
- 2026-11-12: **Part B done.** Integration `Two_stock_changes_from_the_same_version_only_the_first_is_saved`; the race
  test's comment points to it. **Differs from B1's reasoning:** the review assumed the `RowVersion` check depends on
  `AuditInterceptor` marking the product modified. Measured: the test also passes with that rule switched off – EF Core
  checks the owner's row version itself when an owned value in the same row changes. It **fails** with the row version
  switched off (`IsConcurrencyToken(false)`, pending-model warning suppressed for the experiment only). Build 0
  warnings; 26 + 108 + 184 unit tests, 136 integration tests twice – green.
- 2026-11-12: **Part C done.** `OutboxProcessor`: `BatchSize` 20 → 5, `DefaultSendTimeout` 30 s per send (a timeout is
  a failed attempt with `LastError` "Timeout: …"), no send starts with less than that left of the lease (the rest of
  the batch waits for its lease, logged as a warning). `ProcessDueAsync` returns the number handled. The background
  service opens a new scope per batch (and for retention). `SendTimeout` is an `internal init` property so the test
  can use 100 ms. Tests: Application `No_send_starts_when_the_lease_would_run_out_during_it` (checked: **fails without
  the check**), `A_send_that_hangs_is_cancelled_and_counts_as_a_failed_attempt`; `FakeEmailSender.BeforeSend`. Docs:
  `architecture.md` outbox section. Build 0 warnings; 26 + 108 + 186 unit tests, 136 integration tests twice – green.
- 2026-11-12: **Part D done.** **Name differs from the plan:** `Order.MaxPlacedOrdersPerCustomer` (= 3) and
  `OrderErrors.TooManyPlacedOrders` (`Order.TooManyPlacedOrders`) instead of "open" – in `Order`, `IsOpen` already
  means Placed **or** Shipped, and the limit counts only Placed. `CheckoutService` counts right after finding the
  customer, before the basket is loaded. The error code does not start with `Basket.`, so the checkout page shows it
  (the basket is fine). Tests: Application (the 4th is refused, nothing saved; shipped and cancelled orders do not
  count), integration through the checkout page. Docs: `architecture.md` §3. Build 0 warnings; 26 + 108 + 188 unit
  tests, 137 integration tests twice – green.
- 2026-11-12: **Part E done.** `global.json` `10.0.404`, `rollForward: latestPatch` (was `10.0.100` +
  `latestFeature`, which locally already resolved to 10.0.404 while CI installed 10.0.100 – so nothing changes on
  this machine, only in CI). README prerequisites explain it. Checked: `dotnet --version` = 10.0.404, both locked
  restores (solution and `grant-sql-access.cs`) OK, build 0 warnings, all tests green (integration twice). **Proven
  only by the PR build**: that the agent installs 10.0.404 and still builds with 0 warnings.
- 2026-11-12: **Part F done.**
  - **F1 differs from the plan – no GRANT.** Measured in a throw-away SQL Server 2022 container (removed afterwards):
    a user with only `db_datareader` + `db_datawriter` gets `NEXT VALUE FOR dbo.OrderNumbers` (1000), so the explicit
    grant is not needed; `grant-sql-access.cs` says so in a comment. E7 of Phase 12 is closed by this measurement
    (Azure SQL uses the same permission model; a real checkout in Azure remains the final proof).
  - F2: `main.bicep` firewall comment (any Azure tenant, Entra-only auth is the protection); `isFreeTier` without the
    unreachable `D1`. `az bicep build`: OK. `azure-setup.md` had no such sentence.
  - F3: `OVERVIEW.md` (audit trail postponed; roadmap item 13), `architecture.md` §1 (what Web uses from
    Infrastructure), `testing.md` (Helpers table in one piece; deterministic concurrency tests), README solution
    layout, MCP price descriptions ("greater than zero, at most 2 decimals").
  - **Found during the checks – a test bug:** `OutboxTests.Processors_running_at_the_same_time_send_every_message_exactly_once`
    failed once in ~14 full runs after Part C (never alone, 0 of 8). Cause (by reasoning, not reproduced): the test's
    drainers stop when their claim finds nothing, also while the app's background service still holds a claimed,
    unsaved batch; the test then counted "40 sent" too early. Smaller batches (Part C) make that window slightly more
    likely. Not a product bug (no double send). Fix: wait (poll, 15 s timeout) until all 40 are saved, then assert
    exactly once. Own commit.
  - Build 0 warnings; 26 + 108 + 188 unit tests, 137 integration tests **6 times** – green.

## Summary
All six parts are done on `fix/second-review-findings`, one commit each (plus the plan and the outbox test fix).
Not done: e-mail confirmation, 2FA for the admin, audit trail, `/health/ready` throttling, rollback after a failed
smoke test, pinned test images, xunit v3. **Owner:** push the branch and open the PR; the PR build proves the SDK pin
(Part E); after the deploy one real checkout in Azure confirms the order number permission (F1).
