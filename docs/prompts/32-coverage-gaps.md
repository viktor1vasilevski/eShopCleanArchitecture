# Phase 32 – Closing the gaps the coverage report found

Read [`docs/testing.md`](../testing.md) ("Which level?", "Pages or services?", "Coverage") and
[`31-code-coverage.md`](31-code-coverage.md) (the first numbers) first.

## Goal
Phase 31's report showed **admin and shop actions that no test ever runs**. Some are plain gaps (nobody wrote the
test), some could hide a bug (a page that was never opened in a test may not even render). This phase gives each of
them a test that checks **what the user gets**, not just that the line ran – and then runs the report again.

## Learning focus
- **Coverage as a to-do list, not a score.** Start from the red lines, ask "what would a user do here, and what should
  happen?", write that test. The number goes up as a side effect.
- **A test that only runs the code is worthless.** Every test here asserts an outcome: the changed price, the removed
  line, the stock that came back, the error message the user sees.
- **The right level.** The rules behind these pages are already tested in Application (with fakes). What is not
  tested is the **page**: the form binding, the redirect, the status message, the authorization. That is an
  integration test through HTTP.

## The gaps (from the Phase 31 report, 2026-12-09)
| Where | Never runs |
|---|---|
| Admin › Discounts | `Edit` (GET, POST), `Enable`/`Disable`, `Delete` (GET, POST) |
| Basket | `Update` (change quantity), `Remove` |
| Admin › Orders | `Index` (the list), `Cancel` |
| Admin › Categories | `Index`, `Delete` (GET, POST) |
| Admin › Reviews | `Reject`, `Delete` |
| MCP | `ListCustomers`, `ListPendingReviews`, `ApproveReview`, `RejectReview` |

Left alone on purpose: `AcsEmailSender` (only in Azure, behind a managed identity), `DesignTimeDbContextFactory`
(only for `dotnet ef`), `LogOnlyEmailSender` (only in Development).

## Decisions
| # | Question | Proposal | Why |
|---|---|---|---|
| G1 | Level | **Integration tests through HTTP** (forms, redirects, the page's text) for the pages; through the **MCP client** for the tools, as `McpTests` does. | The services behind them are covered in Application tests; the pages and tools themselves are the gap. |
| G2 | Where | In the existing test classes by area (`DiscountTests`, `OrderingTests`, `ReviewTests`, `McpTests`, …); a new class only if an area has none. | One place per area, as today. |
| G3 | How many | **One test per user action**, the happy path, plus a failure path only where the page has its own handling (a stale concurrency token, a 404, an error message). | Enough to catch a broken page; not a second copy of the Application tests. |
| G4 | Browser tests | **None added.** | These pages have no JavaScript of their own; HTTP tests see everything that matters. |
| G5 | Bugs found | A bug a new test finds is **fixed in this phase**, with a note in Status. | The point of the exercise. |
| G6 | Afterwards | Run `scripts/coverage.ps1` again and write the new numbers next to Phase 31's in Status. Still no threshold. | Shows the effect; keeps Phase 31's decision. |

## Build
1. For each row of the table: read the action and its view, write the test, watch it pass; then **break the action
   on purpose** (e.g. skip the save) and watch the test fail – a test that cannot fail checks nothing.
2. Fix what the tests find (G5).
3. Coverage report again; Status with before/after.
4. Docs: `testing.md` "Coverage" gets a short "using the report" example from this phase; `OVERVIEW.md` roadmap; this
   file's Status.

## Tests
About 15 new integration tests. Build with 0 warnings; all five test projects green, integration and browser twice.

## Not in this phase
- New features or refactoring of the pages (only fixes for bugs the tests find).
- Mutation testing.
- Tests for code that only runs in Azure.

## Status
Approved 2026-12-09 with the proposed choices G1–G6. Built on branch `test/coverage-gaps`, not committed yet.
- **17 new integration tests**: Ordering 5 (basket quantity, quantity above the stock, remove a line, admin list and
  cancel, cancelling a shipped order), Discounts 3 (edit, switch off and on, delete), Catalog pages 2 (delete an empty
  category, a category with products is kept), Reviews 3 (reject, stale token, delete), MCP 4 (`ListCustomers`,
  `ListPendingReviews` + `ApproveReview`, `RejectReview`, a stale token).
- One helper in TestSupport: `HttpClientExtensions.InputValue(html, name)` – an input's value as the browser would send
  it back (the edit test posts the form as it was opened).
- **Red check, all at once**: the twelve actions and tools were broken on purpose (the use case skipped, the search
  spoiled); exactly the 17 new tests failed, the other 59 of those classes stayed green. Then `src/` was restored.
- **Bugs found: none.** The pages worked; they were only untested.

**Coverage before → after** (all five test projects):

| | Phase 31 | Phase 32 |
|---|---|---|
| Lines | 89.5 % | **92.6 %** |
| Branches | 72.5 % | 75.0 % |
| Methods | 91.0 % | 93.9 % |
| Web | 81.3 % | 88.9 % |
| Application | 96.2 % | 97.2 % |
| Infrastructure | 92.0 % | 92.7 % |
| Domain | 90.6 % | 90.6 % |

- Tests: Architecture 29, Domain 110, Application 298, Integration 227, Browser 4 (integration and browser green twice).
