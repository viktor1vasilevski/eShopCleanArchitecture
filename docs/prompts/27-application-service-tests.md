# Phase 27 – Unit tests for the untested application services

Read [`docs/testing.md`](../testing.md) and the existing tests in `tests/eShopMonolith.Application.Tests/Services`
(e.g. `CheckoutServiceTests`) first.

## Goal
**Every application service has its own fast unit tests.** Five services are covered only by the integration tests
(SQL Server in Docker): `BasketService`, `OrderService`, `OrderAdminService`, `DiscountAdminService` and
`ReviewModerationService`. When such a test fails, it is not clear whether the decision in the service or the database
is wrong, and the feedback takes minutes instead of seconds. After this phase each of them has a test class with
fakes, like the other eleven services.

## Learning focus
The test pyramid in practice: the service's *decisions* (which error, what is saved, what is not saved, what goes to
the outbox, what is counted) are tested with fakes; how EF Core translates the queries stays in the integration tests.

## Today's state (2026-11-25)
- `Application.Tests/Services` has 11 test classes; the five services above have none.
- Fakes exist for the generic repository, orders, baskets, products, categories, outbox, unit of work, metrics.
- Missing fakes: `IDiscountRepository` and `IReviewRepository` (both add `TrySetConcurrencyToken` and one read).

## Decisions
| # | Question | Proposal | Why |
|---|---|---|---|
| T1 | What to test | The **command paths** (add, change, cancel, ship, approve, …) with all their failure branches, plus the read methods that contain **logic of their own**: the basket merged with discount prices, the admin order filter, the discount status filter. Plain pass-through reads (e.g. `GetModerationPagedAsync`) are not tested again. | That is where the service decides something. A pass-through read has nothing to test with fakes. |
| T2 | Concurrency tokens in fakes | The fake's `TrySetConcurrencyToken` returns `false` for a token marked as invalid and records the token it was given. | Enough to test "an unreadable token is a conflict, nothing is saved"; the real row version check is already in the integration tests. |
| T3 | Integration tests | Unchanged. | They prove the SQL side; this phase adds the fast layer, it does not move tests. |

## Build
1. **Fakes**: `FakeDiscountRepository`, `FakeReviewRepository`.
2. **Tests** in `Application.Tests/Services`:
   - `BasketServiceTests` – add to a new / existing basket, unknown or hidden product, not a customer, more than the
     stock, change quantity, remove, the basket with discount prices, the item count;
   - `OrderServiceTests` – cancel gives the stock back and adds the e-mail in one save, someone else's order is
     "not found", a shipped order cannot be cancelled, the metric only after a successful save;
   - `OrderAdminServiceTests` – ship / deliver / cancel with their e-mails (none for "delivered"), invalid
     transitions, not found, failed save not counted, the list filter (status, search, date range), count placed;
   - `DiscountAdminServiceTests` – create / update for a product or a category, missing target, invalid token,
     domain rule broken, enable / disable, delete, the status filter;
   - `ReviewModerationServiceTests` – approve / reject / delete, not found, invalid token, rejecting without a
     reason, count pending.
3. **Docs**: `testing.md` (if it lists the covered services), `OVERVIEW.md` roadmap, this file's Status.

## Tests
This phase *is* tests. Build with 0 warnings; all four test projects green, the integration tests twice.

## Status
Approved 2026-11-25 with the proposed choices (T1–T3). Built on branch `test/application-service-tests`, not
committed yet. 5 new test classes (59 tests), `FakeDiscountRepository`, `FakeReviewRepository`, the shared
`ConcurrencyTokens` check (also used by `FakeProductRepository`) and `EntityTimestamps`. Application tests: 297,
integration tests: 208 (green twice).
