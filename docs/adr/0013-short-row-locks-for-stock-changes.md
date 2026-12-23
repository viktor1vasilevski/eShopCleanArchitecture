# 0013 – A short row lock for every stock change

**Status:** Accepted, Phase 29. Extended in Phase 46 (add stock). Narrows
[0010](0010-optimistic-concurrency-rowversion.md) for checkout and cancel.

## Context
Checkout and cancel read the products, change the stock in memory (`Order.Place`, `Order.Cancel`) and save with
`WHERE RowVersion = @read`. The row version covers the **whole row**, so any other write of the same product in those
milliseconds made the stock change fail: a second buyer with enough stock, an admin's rename, a cancel. The customer
saw "stock changed, try again" without a real reason.

## Decision
- Checkout and both cancels (customer, admin) run in `IUnitOfWork.ExecuteInTransactionAsync`. Before they load their
  products they **lock** them: `SELECT … FROM Products WITH (UPDLOCK, ROWLOCK) WHERE Id = @id`, one statement per
  product, **ordered by id** (`ProductRowLocks`). The locks last until commit or rollback.
- The loads that lock have intent names – `IBasketRepository.GetForCheckoutAsync`, `IOrderRepository.GetForCancelAsync`
  and `GetForCancelByCustomerAsync` – and **throw** outside a transaction.
- **Adding stock** (Phase 46) is the fourth: `IProductRepository.GetForStockChangeAsync`. "Add 20" is right whatever was
  sold since the page was opened, so it needs the lock and no version. "Stock is 25" on the product form is only right if
  nothing was sold, so the form keeps its version check.
- The domain does not change: `Order.Place` still takes the stock and `Order.Cancel` gives it back.
- The `RowVersion` stays. It still guards the admin's form and any write without the lock.
- A retry of `ExecuteInTransactionAsync` (transient error, deadlock victim) starts on a cleared change tracker.

## Consequences
- The second buyer waits a few milliseconds, then reads the fresh stock: "only 2 left" or "out of stock" instead of
  "try again". Proven deterministically: the test sees the other session waiting in `sys.dm_exec_requests`.
- A write that comes during a checkout (an admin's save) waits too. If it read the product before the checkout's
  commit, its own row version is outdated afterwards, so it gets a conflict. That is right: the stock it showed is old.
- Locks in a fixed order: two checkouts with overlapping baskets queue instead of deadlocking.
- Readers are never blocked: an update lock lets plain `SELECT`s through.

## Alternatives
- **Row version only** (before) – correct but too strict: it fails changes that do not collide.
- **Conditional `UPDATE … SET Stock = Stock - @q WHERE Stock >= @q`** – atomic, but it writes the stock past the domain
  and EF Core's change tracker: `Order.Place` would no longer take the stock, or EF would write it twice.
- **`Serializable` isolation** – range locks and more deadlocks for a problem that concerns known rows.
- **A reservation table** – what eShopAzure needs across modules; a monolith with one transaction does not.

## Links
[`29-stock-row-locks.md`](../prompts/29-stock-row-locks.md), [`architecture.md`](../architecture.md) §3 "Basket and
orders – one transaction", [`study-guide.md`](../study-guide.md) tour 5.
