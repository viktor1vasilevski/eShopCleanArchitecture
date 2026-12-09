# 0010 – Optimistic concurrency with a round-tripped `rowversion`

**Status:** Accepted, Phase 2 (`Product`); `Review`, `Order`, `Discount` in Phases 4–6; `Category` in Phase 20.

## Context
Two people (or a person and Claude) can edit the same thing. Without a check, the last save silently overwrites the
first. Two buyers can also race for the last unit of stock.

## Decision
- A shadow **`RowVersion`** (`rowversion` column) on `Category`, `Product`, `Review`, `Order` and `Discount`.
- **Every form or tool that overwrites what was read carries the token**: a hidden form field, and the
  `concurrencyToken` parameter of the MCP tools (`UpdateCategory`, `UpdateProduct`, `ApproveReview`, `RejectReview`).
  It is set back on the entity by `Repository.TrySetRowVersion` before saving.
- A conflict becomes `CommonErrors.ConcurrencyConflict` (or `OrderErrors.StockChanged` at checkout). The form keeps
  the user's input and the old token, so saving keeps failing until they reload.
- Deletes and one-click state changes (block a customer) carry no token: they overwrite nothing typed.

## Consequences
- The last unit of stock: only one save wins – no conditional SQL `UPDATE`, no reservation table. Since Phase 29 the
  checkout and the cancels also **lock** their products for the few milliseconds of the request
  ([0013](0013-short-row-locks-for-stock-changes.md)): the row version alone failed changes that did not collide.
- A customer's cancel and an admin's ship of the same order cannot both succeed.
- Proven deterministically (two scopes load the same row, both save) as well as with a race
  (`OrderingTests`).
- Claude must read before it writes; the server instructions say so.

## Alternatives
- **Last write wins** – silent data loss.
- **Pessimistic locks** – held across a user's think time; impossible over HTTP.

## Links
[`architecture.md`](../architecture.md) §4 "Optimistic concurrency", [`20-consistency-gaps.md`](../prompts/20-consistency-gaps.md).
