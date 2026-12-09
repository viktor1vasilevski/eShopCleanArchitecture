# Phase 29 – A short row lock for every stock change

Read [ADR 0010](../adr/0010-optimistic-concurrency-rowversion.md), [`architecture.md`](../architecture.md) §3
"Basket and orders – one transaction" and `CheckoutService` first.

## Goal
**A checkout fails only for a real reason, such as not enough stock. It must not fail because someone else touched
the same product row at the same time.**

Today the checkout reads the products, `Order.Place` takes the stock in memory, and `SaveChanges` writes
`UPDATE Products … WHERE RowVersion = @read`. The `RowVersion` covers the **whole row**, so these cases all end in
"stock changed, please try again":
- two customers buy the same popular product at the same moment, even with 100 units in stock;
- the admin renames the product, or Claude changes its description, while a customer is at the checkout;
- an order of the same product is cancelled (stock given back) at that moment.

None of these is a real problem. Each one costs a customer a sale. The same happens to the cancel: a customer's cancel
fails because someone bought the product a moment earlier.

## Learning focus
**Optimistic vs pessimistic concurrency, and where each one fits.**
- *Optimistic* (`RowVersion`) is right across a person's **think time** (an edit form open for minutes): no lock can
  be held that long, and a conflict there means "you overwrite what you did not see".
- *Pessimistic* (a lock) is right **inside one request** that reads, decides and writes within milliseconds. The
  second buyer waits a few milliseconds, then reads the fresh stock and gets the true answer ("out of stock") instead
  of "try again".
- **Deadlocks**: every stock change locks its products in the **same order** (by id). Two checkouts with overlapping
  baskets then queue instead of deadlocking. If SQL Server still picks a deadlock victim (error 1205), the retrying
  execution strategy runs the use case again.

## Why not the conditional `UPDATE` from the review
The review suggested `UPDATE Products SET Stock = Stock - @q WHERE Id = @id AND Stock >= @q`. It is atomic, but it
writes the stock **past the domain**: `Order.Place` would no longer take the stock (or EF Core would write it a second
time), and the change tracker's state of the owned `Stock` value would have to be hand-edited. That is fragile code
in a project meant to teach. With the lock, the domain stays as it is (`Order.Place` takes the stock, `Order.Cancel`
gives it back) and only the **loading** changes.

## Today's state (2026-12-09)
- `CheckoutService` loads with `IBasketRepository.GetForCustomerAsync` and saves once. There is no transaction of its
  own; the race is decided by `RowVersion`.
- The customer's and the admin's cancel load with `IOrderRepository.GetWithLinesForCustomerAsync` /
  `GetWithLinesAsync` (used only for the cancel) and save once.
- `Order.Cancel` changes the status **before** it checks that the products are loaded (the review's nit). Nothing is
  saved then, but it breaks the entity's own rule: check first, then change.

## Decisions
| # | Question | Proposal | Why |
|---|---|---|---|
| L1 | Lock or conditional `UPDATE` | A **row lock** (`UPDLOCK, ROWLOCK`) on the products, taken before they are loaded, held until the transaction ends. | The domain keeps taking and giving back the stock. Only the load changes (see above). |
| L2 | Which use cases | The three that change stock: **checkout, customer cancel, admin cancel**. The admin's product form stays optimistic. | A form is open for minutes: optimistic is right there. If a sale happened meanwhile, the form's stock number is outdated, so its conflict is a real conflict. |
| L3 | Lock order | One statement per product, in a **fixed order by id**, at most 20 (a basket's `MaxLines`). | The same order everywhere prevents deadlocks between stock changes. One seek per row locks exactly that row, never a range. |
| L4 | Where the lock lives | In the repositories, behind intent-named methods: `IBasketRepository.GetForCheckoutAsync`, `IOrderRepository.GetForCancelAsync` / `GetForCancelByCustomerAsync` (replacing `GetWithLines…`). They **throw** outside a transaction. | A lock without a transaction ends with the statement, so it would protect nothing. Failing loudly turns a silent bug into a clear one. |
| L5 | Transaction | The three use cases run in `IUnitOfWork.ExecuteInTransactionAsync` (read committed; the lock does the work). | It already exists (Phase 21), runs inside the retrying execution strategy and clears the change tracker after a failure. |
| L6 | `RowVersion` on `Product` | **Kept**. | It still protects the admin's form and anything that changes a product without the lock. |
| L7 | `Order.Cancel` | Check that every line's product is loaded **before** changing the status. | Check first, then change, like `Order.Place`. |

## Build
1. **Domain**: `Order.Cancel` checks first (L7) + a domain test.
2. **Application**: `IBasketRepository.GetForCheckoutAsync`; `IOrderRepository.GetForCancelAsync`,
   `GetForCancelByCustomerAsync` (the two `GetWithLines…` removed). `CheckoutService`, `OrderService.CancelAsync`,
   `OrderAdminService.CancelAsync` inside `ExecuteInTransactionAsync`.
3. **Infrastructure**: `ProductRowLocks` (one place for the lock statement), used by `BasketRepository` and
   `OrderRepository`. No migration: no schema change.
4. **Tests**:
   - Application: the three use cases run as one transaction and load through the locking methods; fakes updated.
   - Integration: *a product saved by someone else waits for the checkout's lock, and the checkout succeeds*. This is
     deterministic: the test sees the waiting session in `sys.dm_exec_requests` instead of sleeping. Without the lock
     the other save would go through first and the checkout would fail, so the test fails then too. *Locking outside
     a transaction throws*. The race for the last unit now always ends in "out of stock" (`Basket.CannotPlace`), never
     in "try again".
5. **Docs**: new ADR 0013 (ADR 0010 stays, with a link), `architecture.md` §3/§4, `study-guide.md` (concurrency tour),
   `OVERVIEW.md` roadmap, this file's Status.

## Not in this phase
- The "at most 3 open orders" count can still be passed twice by two simultaneous checkouts of the same customer
  (documented as a brake, not an invariant). It would need a lock on the customer.
- The order number's year comes from the clock; the sequence does not restart each year.

## Status
Approved by the owner on 2026-12-09 ("write the plan and start"), with the proposed choices L1–L7. Built on branch
`feature/stock-row-locks`, not committed yet.
- Built as planned. Additionally, a retry of `ExecuteInTransactionAsync` now starts on a cleared change tracker: without
  that, a retried checkout would see the basket the failed attempt had already emptied in memory.
- `FakeUnitOfWork.InTransaction` (an `AsyncLocal`) lets the fakes of the locking loads throw outside a transaction,
  like the real ones.
- The red check was done by hand: without `WITH (UPDLOCK, ROWLOCK)` the race test and the new waiting test fail.
- Tests: Domain 110, Application 298, Architecture 29, Integration 210 (green twice).
