# Phase 18 – Let the serverless database sleep

Read [`docs/OVERVIEW.md`](../OVERVIEW.md) and the analysis
[`docs/analysis/project-analysis-2026-11-15.md`](../analysis/project-analysis-2026-11-15.md) first (findings D0–D2, I1–I3,
I8). This phase implements its "top 3 actions".

## Goal
The Azure SQL database should be awake only while the shop needs it. Since the free monthly amount is billed past
the limit (`freeLimitExhaustionBehavior: 'BillOverUsage'`), every unnecessary connection costs money. After this phase
**the app never wakes the database just to check something**:
- only a visitor, a real outbox message, or a deploy wakes the database;
- after the last real use, the database pauses after 15 minutes instead of 60;
- a budget alert warns the owner before an unexpected bill arrives.

## Learning focus
What keeps a serverless database awake, and how to design background work around that: signals instead of polling,
and housekeeping that waits until the database is awake anyway.

## Today's state (2026-11-15)
- `OutboxBackgroundService` runs a claim query every 5 s for the whole life of the process. The database pauses only
  60 min after the **process** stops.
- At every start in Production, `Program.cs` waits for `SeedIdentityAsync` before it serves anything. The outbox
  retention and `AuditRetentionService` also run straight after start. So every F1 cold start wakes the database, even
  when the request that woke the app was for `/health` or a static file.
- `autoPauseDelay: 60`; there is no budget.
- Every push to `main` deploys, docs-only pushes included. A deploy runs migrations, the SQL grant script, an app
  restart and the smoke test, so it wakes the database for 60+ minutes.
- `docs/azure-setup.md:13` and `08-azure.md:17` still say "auto-pause at the limit".

## Decisions
| # | Question | Proposal | Why |
|---|---|---|---|
| E1 | How the outbox learns about a new message | An **in-process signal**: a `SaveChanges` interceptor sees `OutboxMessage` rows being added. After the save succeeds, it wakes the background service, which sends at once. There is no polling. | The message is written by this same process, so the process already knows the exact moment. Polling every 5 s only asks "anything new?" and almost always gets "no". |
| E2 | Retries | A failed send already sets `NextAttemptAtUtc` (2 s … 5 min back-off). The background service keeps the earliest of those times in memory and wakes then. | A retry is real work, so waking the database for it is fine. It happens minutes after an order, while the database is usually still awake. |
| E3 | Work nobody signalled (a lease from a crashed instance, retries left over from before a restart, a message from another instance) | A **sweep** (one claim round) runs only when **someone else** used the database in the last 5 minutes, and at most once every 5 minutes. The background service's own queries do not count. If nobody uses the shop, nothing runs. | **Owner's choice (2026-11-15): this option.** The alternative, a fixed sweep every 15 minutes, could wake a paused database by itself. |
| E4 | How "the database is awake" is known | A small singleton `DatabaseActivity`. A `DbConnectionInterceptor` updates its time whenever a connection opens, except for connections opened by the background work itself. Nothing is stored and there is no extra query. | Opening a connection is exactly what wakes and keeps the database awake, so it is the right signal. |
| E5 | Outbox retention, audit retention | They run in the sweep: outbox retention at most hourly, audit retention at most daily. They no longer run at start. | Deleting old rows is never urgent. It can wait until the database is awake for another reason. |
| E6 | Identity seeding (roles, first admin) | It no longer blocks startup. It runs **once per process, in the first sweep**, and only in Production, as today. Development keeps migrate + seed at start, and Testing stays as it is. A failure is logged and tried again in the next sweep. | The admin still comes from Key Vault, as today. The pipeline cannot do the seeding, because it never sees the secrets (by design). On the first deploy the smoke test (`/health/ready`) opens a connection, so the admin exists seconds after the deploy. |
| E7 | Auto-pause | `autoPauseDelay: 60 → 15` (the serverless minimum). | Every wake is billed for at least 15 minutes instead of 60, a quarter of the cost. |
| E8 | Budget alert | **Not in Bicep.** The owner already has a monthly budget of 10 USD with alerts, set by hand in the portal (2026-11-15). `azure-setup.md` records it. | A second budget would only repeat the same alerts. The budget holds the owner's e-mail address, which does not belong in the repo. |
| E9 | Docs-only pushes | `trigger.paths.exclude: docs, README.md, CLAUDE.md` in `azure-pipelines.yml`. A push that changes only those runs no pipeline at all. | A docs change cannot break the build, and it should not cost database time. |
| E10 | The 5-second setting | `Outbox:PollInterval` is removed. In its place comes its own section, `BackgroundWork:` (`SweepInterval` 5 min, `ActivityWindow` 5 min, `CheckInterval` 30 s – in memory only, `FailureRetryDelay` 1 min). Tests set them shorter. | The old name would no longer be true. The background work does more than the outbox now (retention, seeding), so the settings got a section of their own instead of `Outbox:`. |

## Build
1. **Infrastructure**:
   - `DatabaseActivity` and its connection interceptor (E4);
   - an `OutboxSignal` with an interceptor on `SavingChanges`/`SavedChanges` (E1);
   - `OutboxBackgroundService` rewritten as a loop that waits, in memory only, for a signal, a known retry time or a
     due sweep (E2, E3, E5);
   - `AuditRetentionService` folded into the same sweep (E5);
   - seeding moved into the first sweep (E6);
   - `IOutboxProcessor.ProcessDueAsync` returns the earliest `NextAttemptAtUtc` of the round as well as the count.
2. **Web**: in Production, `PrepareDatabaseAsync` no longer seeds (E6). `Program.cs` comment updated.
3. **Infra**: `autoPauseDelay: 15` (E7). No budget resource (E8).
4. **Pipeline**: `paths` exclude (E9).
5. **Docs**: `azure-setup.md` (cost line I8, budget, "the admin appears after the first request"), `08-azure.md:17`,
   `architecture.md` (outbox section), README (if settings change), `OVERVIEW.md` (phase list), this file's Status.

## Tests
- Integration:
  - an order e-mail goes out right after checkout without any polling;
  - **an idle app runs no SQL**: after start-up, with no requests, a listener on SqlClient diagnostics records zero
    commands over several sweep intervals;
  - a request (database used) triggers the sweep, which picks up a message nobody signalled;
  - a failed send is retried at its `NextAttemptAtUtc`;
  - Production start-up does not touch the database, and the admin is seeded after the first request;
  - retention runs in a sweep, not at start;
  - the existing outbox concurrency test and the retention test still pass.
- Application: `OutboxProcessor` returns the earliest retry time.

**To prove, not assume:**
- that Azure accepts `autoPauseDelay: 15` for a free-offer database (the deploy decides; if it is refused, the plan
  goes back to the owner);
- that *Contributor* can create the budget and that `contactRoles: ['Owner']` reaches the owner through the
  subscription-level assignment (check the first alert e-mail, or the budget in the portal).

## Costs
None added. A budget costs nothing. The phase lowers the SQL cost.

## Out of scope
Protecting `/health/ready` (S2), the MCP key (S1), output caching (P1), Bicep lint in the Build stage (I5). These are
separate items in the analysis.

## Status
Approved 2026-11-15 (E3: sweep only while the database is in use; E8: the budget already exists, by hand). Built on
branch `fix/database-idle-wakeups`, not committed yet.

- **Done**:
  - Application: `OutboxRound` (`Handled`, `NextDueAtUtc`); `IOutboxProcessor.ProcessDueAsync` returns it.
  - Infrastructure:
    - `Background/` – `BackgroundWorkService`, which replaces `OutboxBackgroundService` and `AuditRetentionService`;
      `DatabaseActivity` with the metric `shop.database.connections` (tag `source`); `ISweepTask`.
    - `OutboxSignal` and `OutboxSignalInterceptor` (signals after the save, or after the caller's transaction).
    - `DatabaseActivityInterceptor`.
    - Sweep tasks `OutboxRetentionTask`, `AuditRetentionTask`, `IdentitySeedingTask`.
    - `BackgroundWorkOptions`; `Outbox:PollInterval` removed.
  - Web: `AddDatabaseStartup` (Production → seeding in the background); `PrepareDatabaseAsync` migrates and seeds in
    Development only.
  - Infra: `autoPauseDelay: 15`. Pipeline: `paths.exclude`.
  - Docs: README, `architecture.md`, `azure-setup.md` (costs, budget, admin after the first request), `08-azure.md`,
    `OVERVIEW.md`.
- **Tests**:
  - Application: five new `OutboxProcessorTests` (when a round is due again).
  - Integration: `BackgroundWorkTests` (5):
    - an idle app opens no connection;
    - a new message is sent at once;
    - an unannounced message waits while the database is idle, then goes out after a request;
    - a failed send is retried after its back-off;
    - Production start-up opens no connection, and seeding waits for the first use.
  - Existing tests adapted to `OutboxRound`.
- **Proven**: `CanConnect` of the readiness check counts as database use (the seeding test goes through
  `/health/ready`). EF Core's `IDbTransactionInterceptor` has default implementations, so one class can be both
  interceptors.
- **Still to prove at the first deploy**: that Azure accepts `autoPauseDelay: 15` for the free-offer database. If not,
  the deploy fails at the Bicep step, before anything else changes.
