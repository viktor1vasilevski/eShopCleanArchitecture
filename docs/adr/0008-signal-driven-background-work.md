# 0008 – Background work driven by signals, so serverless SQL can sleep

**Status:** Accepted, Phase 18; failure back-off in Phase 23.

## Context
The database is Azure SQL serverless on the free offer: it pauses after 15 idle minutes and, past the free 100,000
vCore-seconds a month (~55 awake hours), it is billed while awake. Each wake-up costs at least 15 minutes.
*(Since 2026-11-23 it pauses until the next month at the free limit instead of being billed; Azure then allows only
the default 60-minute auto-pause delay, so each wake-up uses at least 60 minutes of the free amount.)* An outbox
that polls every few seconds – the first design – keeps it awake all day.

## Decision
`BackgroundWorkService` waits **in memory** and touches the database only for:
- **a signal**: `OutboxSignalInterceptor` sees a committed save with outbox messages and wakes the work;
- **a known retry**: the earliest back-off or lease end returned by the last round;
- **a sweep** (every 5 min at most) – only if a request used the database in the last 5 minutes
  (`DatabaseActivity`, fed by `DatabaseActivityInterceptor`; the background's own connections do not count). Sweeps
  run the unannounced-message claim and the `ISweepTask`s: outbox and audit retention, and in Production the identity
  seeding.

Nothing runs at start-up. A round that keeps failing backs off from 1 minute, doubling to 1 hour, reset on success.

## Consequences
- A quiet day costs almost nothing: metric `shop.database.connections` with `source = background` stays at zero.
- A message nobody announced (a crashed instance's lease) waits until the next visitor wakes the database.
- The admin in Azure is seeded after the first request that uses the database, not at start-up.
- Proven by `BackgroundWorkTests` and `BackgroundFailureBackoffTests`.

## Alternatives
- **Polling** – simple, keeps the database awake.
- **Always-on timer with a long interval** – each tick still wakes it.
- **A queue service** – cost and a second system for one sender.

## Links
[`architecture.md`](../architecture.md) "Order e-mails", [`18-database-idle-cost.md`](../prompts/18-database-idle-cost.md),
[`23-background-failure-backoff.md`](../prompts/23-background-failure-backoff.md).
