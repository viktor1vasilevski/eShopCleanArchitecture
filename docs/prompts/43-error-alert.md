# Phase 43 – An e-mail when the shop fails

## Goal
When a customer gets an error page, or the shop gives up on something (an order e-mail, an image upload), the owner gets
an e-mail within a day. Until now nobody knows unless they open Application Insights and look.

## Learning focus
- **An alert is worth only as much as it is believed.** One that cries wolf every day is ignored on the day it matters,
  so the question is not "which errors exist" but "which errors need a person".
- **Test an alert against the past**: the logs already contain real failures and real noise; a query that finds the first
  and not the second is proven before it is deployed.
- **The parts in Azure**: a *log search alert rule* (the question and how often it is asked) and an *action group* (who is
  told), so the same people can be told about many rules.

## What the logs say (30 days to 2026-12-22)
| Logged as an error | How often | Needs a person? |
|---|---|---|
| EF Core: connection to the sleeping database refused, then retried | 51 | No: the free database pauses, and waking it takes a retry |
| EF Core: a command timed out right after a deployment | 2 | No: the same, in the background work |
| A customer got a 500 (`GlobalExceptionHandler`) | 2 | **Yes** |

An alert on "any error" would send an e-mail almost every day. The query of A2, run on these 30 days, finds exactly the
two failures (2026-11-23 and 2026-12-21).

## Decisions
| # | Decision | Why |
|---|---|---|
| A1 | One log search alert rule in Bicep, on the existing Log Analytics workspace. | Telemetry is there already; nothing changes in the app. |
| A2 | It fires on a response of 500 or more, **or** an error logged by the shop's own code (category `eShopMonolith…`). | What a customer saw, and what the shop gave up on. Errors of EF Core and Azure libraries are the cause, not the failure: if they matter, one of the two follows. |
| A3 | Asked **once a day**, about what arrived in the last 24 hours. | Only the owner uses dev, so nobody waits for a quick reaction. Counted by arrival time, because telemetry comes a few minutes late and would fall between two days. A shop with customers would ask every 5–15 minutes: one value in Bicep. |
| A4 | So at most one e-mail a day, however many failures; none for "resolved". | It says "go and look", not how often it happened. |
| A5 | The e-mail address is a **secret variable of the pipeline** (`alertEmail`), passed to Bicep like the readiness key. | The repository is public and the address is personal data. The resource itself stays in Bicep, unlike the budget. |
| A6 | A 503 of the assistant counts too. | The customer saw "not available". If it turns out to be noise, the query leaves it out. |

## Cost
At most about **0.50 USD a month** (the price of one rule at 15 minutes, the least frequent one in the price list; Azure
retail prices, West Europe, 2026-12-22). The first 1,000 e-mails a month are free.

## Build
1. `infra/main.bicep`: the action group, the rule, and a `@secure()` parameter `alertEmail`; `infra/main.dev.bicepparam`
   reads it from the environment.
2. `azure-pipelines.yml`: the variable goes to the what-if and the deployment; a missing one stops the deployment with a
   clear message. The Bicep lint in Build uses a throw-away address.
3. Docs: `azure-setup.md` (resource, cost, the variable), `deployment.md`, `architecture.md` (what is alerted and what is
   not), `troubleshooting.md` (an alert came – where to look), `OVERVIEW.md`.

By hand, by the owner, before the merge: create the secret variable `alertEmail` in the pipeline.

## Verification
- Bicep build and lint without warnings; `what-if` shows two resources created and nothing deleted. Shown to the owner
  before the merge.
- The deployed query is run once more on the last 30 days: the two known failures, nothing else.
- The owner presses *Test* on the action group in the portal: the e-mail arrives (and is not in the spam folder).

There is no test that breaks the shop on purpose: dev has no safe way to cause a 500.

## Not in this phase
- **Noticing that the app is down while nobody uses it.** That needs a ping every few minutes, which would keep the F1 app
  and the serverless database awake and use up their free amounts. The smoke test covers every deployment.
- An alert when the daily telemetry cap (0.1 GB) is reached: after it no telemetry arrives, so no alert either.
- SMS, Teams, other environments, a dashboard.

## Status
- [x] Plan approved (2026-12-22), with one check a day instead of one every 15 minutes
- [x] Built (branch `feature/error-alert`): Bicep lint without warnings; the pipeline YAML and the template accepted by
  Azure without running them; `what-if` shows two creates (the action group and the rule), nothing deleted
- [x] The query from the Bicep file, run on the last 31 days: the failures of 2026-11-23 and 2026-12-21, nothing else
- [x] The secret variable `alertEmail` created (by the owner)
- [x] Merged (PR #16) and deployed (2026-12-22, run 20261222.8)
- [x] *Test* on the action group: the e-mail arrived (by the owner, 2026-12-22). The first try failed: Azure wants a new
  address confirmed with a one-time code, which the plan did not foresee (`azure-setup.md`, step 11)
