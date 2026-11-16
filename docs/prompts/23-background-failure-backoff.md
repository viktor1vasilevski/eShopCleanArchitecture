# Phase 23 – Back-off for a background round that keeps failing

Read [`docs/OVERVIEW.md`](../OVERVIEW.md), [`18-database-idle-cost.md`](18-database-idle-cost.md) and the analysis
[`docs/analysis/project-analysis-2026-11-15.md`](../analysis/project-analysis-2026-11-15.md) (finding D1) first.

## Goal
**A background error that does not go away must not keep the database awake.** Today a failed outbox round is tried
again after `FailureRetryDelay` (1 min). That retry is itself "real work", so a lasting error repeats every minute,
forever. Examples: a claim that no longer fits the schema, or a permission taken from the app's SQL user. Each attempt
opens a connection, the serverless database never pauses, and it is billed 24/7 (about 1.3M vCore-s, or $150–200 a
month). After this phase the wait doubles after each failure, up to one hour, and starts again from one minute after
a success.

## Learning focus
Exponential back-off with a cap and a reset, the standard answer to "retry, but do not hammer".

## Today's state (2026-11-15)
- `BackgroundWorkService.ExecuteAsync`, catch block: `retryAtUtc = signalled || retryDue ? now + FailureRetryDelay : retryAtUtc`.
- Each failure logs one Warning ("Processing the outbox failed; trying again later.").
- `BackgroundWorkTests` covers the idle app, signal, sweep and send retry, but not a round that always throws.
- A failed **sweep task** is not affected: it waits for the next sweep, and a sweep only happens while requests use the
  database.

## Decisions
| # | Question | Proposal | Why |
|---|---|---|---|
| H1 | How the wait grows | 1, 2, 4, 8, 16, 32, then 60 min (new `BackgroundWork:MaxFailureRetryDelay`, default 1 h). A successful round resets it to 1 min. | In the worst case that is 24 wake-ups a day instead of 1,440. A short glitch (database resuming) is still retried after 1 min. |
| H2 | A new signal (a fresh order) during the back-off | It is tried **at once**, as today. The failure count keeps growing if it fails again. | A request has just used the database, so it is awake anyway and the try costs nothing extra. The e-mail goes out as soon as the problem is fixed. |
| H3 | Logging | A Warning per failure, as today (now at most hourly). One **Error** when the wait reaches the cap: "keeps failing, trying hourly". | Under normal conditions the log stays quiet. A lasting fault becomes visible as an Error in App Insights without flooding the 0.1 GB/day cap. |

## Build
1. **Infrastructure**:
   - `BackgroundWorkOptions.MaxFailureRetryDelay`, validated as ≥ `FailureRetryDelay`;
   - in `BackgroundWorkService`, a counter of consecutive failed rounds, the doubled wait (H1), a reset on success, and
     the Error log at the cap (H3).
2. **Docs**: `architecture.md` (background work), `OVERVIEW.md`, this file's Status.

## Tests
- Integration (`BackgroundWorkTests`, fake time): an outbox processor that always throws.
  - Over a simulated 3 hours, the attempts come at 1, 2, 4, 8, 16, 32 min, then hourly (about 9 instead of 180).
  - After a success the next failure waits 1 min again.
  - A signal during the back-off is tried at once.
- The existing background tests stay green.

## Costs
None. This removes a risk of about $150–200 a month.

## Out of scope
The sweep window and pooled connections (D2), the MCP key (S1), outbox e-mail give-up (P1).

## Status
Approved 2026-11-16 with the proposed choices (H1–H3). Built on branch `fix/background-failure-backoff`, not
committed yet.

- **Done**:
  - Infrastructure:
    - `Background/FailureBackoff` (doubling, cap, reset, "just reached the maximum");
    - `BackgroundWorkService` uses it in the catch of a round with real work, and resets it after a successful round;
    - new Error log "failed N times in a row; trying again only every …";
    - `BackgroundWorkOptions.MaxFailureRetryDelay` (1 h), validated as ≥ `FailureRetryDelay`.
  - Docs: `architecture.md` (background work), `OVERVIEW.md`.
- **Tests**: `BackgroundFailureBackoffTests` (5), in the integration project, which can see Infrastructure's internals.
  They need no Docker: the service runs alone with a failing processor and milliseconds.
  - the sequence 1, 2, 4, 8, 16, 32, 60, 60 min, the Error flag only at the cap, and the reset;
  - 500 failures stay at the cap;
  - a real run: about 7 tries in 3.5 s instead of about 35, and exactly one Error;
  - after a success the next failure waits the first delay again;
  - a new signal during a long back-off is tried at once.
- **Results**:
  - Release build with 0 warnings;
  - Architecture 26, Domain 108 and Application 238 green;
  - integration 207 (202 old + 5 new) green, **twice**.
- **Pipeline run 337 (first push) failed**: in the real-clock run, the first retry, due after 100 ms, came after 929 ms.
  The 2-core agent was busy starting the other tests' web apps and containers. It was a fragile test, not a bug.
  - The exact sequence stays proven by the clock-free tests.
  - The real-clock tests now assert only one-sided bounds: a stall can make a wait longer, never shorter. They no
    longer check the first wait; they check fewer tries than without a back-off, a last wait close to the maximum, and
    one Error.
  - They run in a new `RealClockCollection` with parallelization disabled, i.e. alone after the parallel tests.
  - Re-checked: the full integration suite green twice; the 5 tests green 3 times under full CPU load (a busy loop on
    every core).
