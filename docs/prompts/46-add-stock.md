# Phase 46 – Add stock

## Goal
Five cups are left and twenty more arrive. Today the admin opens the product form and types 25. If a customer buys two
meanwhile, saving fails with "changed by someone else" and the admin starts again. After this phase the admin types
**+20**, and the shop adds it to whatever is there at that moment: 3 + 20 = 23, no conflict.

## Learning focus
- **A new value or a change?** "Stock is 25" is only right if nothing happened since it was read, so it needs a version
  check. "Add 20" is right whatever happened, so it needs a short lock instead.
- **The price of a change**: repeating "stock is 25" does no harm, repeating "add 20" gives 40. A retry and a double
  click, harmless until now, must be thought about.

## What exists
- `Product.IncreaseStock(quantity)` (used by a cancelled order) already checks "greater than zero" and "too large".
- `ProductRowLocks` and [ADR 0013](../adr/0013-short-row-locks-for-stock-changes.md): checkout and both cancels lock the
  product row, read it, change it and commit.
- `ExecuteInTransactionAsync(isCommitted)` (Phase 44) for a commit without an answer.
- The audit trail records every change of `Product.Stock`, old and new value.
- No form is protected against a double click.

## Decisions
| # | Decision | Why |
|---|---|---|
| S1 | A new use case `IProductService.AddStockAsync(id, AddStockRequest)`. The product form keeps "stock is N" and its version check. | Correcting a count and receiving goods are two different things. On the form a conflict is right: the number the admin saw is old. |
| S2 | **A small page of its own**, `/Admin/Products/AddStock/{id}`, linked from each row of the product list: the name, the stock now, one field. | An input in every row makes the list crowded, above all on a phone. Inside the product form it would throw away what is typed in the other fields. |
| S3 | Between **1 and 10,000** at a time. | A typing mistake (200000) is refused. No setting: nobody needs to change it. |
| S4 | The product is locked, read and saved in one transaction: `IProductRepository.GetForStockChangeAsync`, which throws outside a transaction. | The rule of ADR 0013 for every stock change. A checkout of the same product waits a few milliseconds. |
| S5 | `isCommitted` compares the row version: the one after our save is still there, so it was saved. | Without it a lost answer would add the 20 twice. |
| S6 | A form marked `data-submit-once` disables its button after the first click (`site.js`). | Two clicks would add 40. |
| S7 | The message says the result: *"Added 20 to "Mug". 23 in stock now."* | The admin sees at once if something is wrong. |
| S8 | **An MCP tool `AddStock`.** | "Twenty mugs arrived" is a natural sentence to Claude. Today `UpdateProduct` needs every field and the token, and has the same conflict. Marked as not idempotent, so a client does not repeat it by itself. |

### What S5 does not cover
If the answer is lost **and** somebody buys the product before the retry (well under a second to a few seconds), the
version has changed again and the 20 are added twice. To be sure, each delivery would need a row of its own
(`StockDelivery`: product, quantity, when), which means a table, a migration and a clean-up. For one admin this is too
much; the message and the audit trail show it.

## Build
1. Tests first:
   - **Application**: adds to the current stock; 0, negative and 10,001 are refused; unknown product; runs as one
     transaction through the locking load.
   - **Integration**: a sale between opening the page and saving does not matter (5 − 2 + 20 = 23); two additions at the
     same time both count; a lost commit answer adds once (`DatabaseFaults`); the load outside a transaction throws; the
     page, its error message and the audit entry; the MCP tool.
   - **Browser**: a second click does not send the form again.
2. Application: request, validator, service method, repository method. Infrastructure: `ProductRepository`.
3. Web: the action, the view, the link in the list, `site.js`, `ProductTools.AddStock` and its name in
   `McpConventionTests`.
4. Docs: ADR 0013 (a fourth use case that locks), `architecture.md`, `mcp-server.md`, `study-guide.md` (tour 5),
   `OVERVIEW.md`.

No migration, no new setting, no Azure resource, no cost.

## Not in this phase
- Taking stock away (broken, lost): the product form does it.
- A history of deliveries, suppliers, purchase prices.
- Adding stock to many products at once.

## Status
- [x] Plan approved (2026-12-23): a page of its own, at most 10,000 at a time, with the MCP tool
- [x] Built (branch `feature/add-stock`): the new tests failed before the change, and each guard (lock, `isCommitted`,
  `data-submit-once`) was taken out once to see its test fail; 0 warnings, all five test projects pass, integration and
  browser tests twice
  - The first browser test clicked twice at full speed and passed without the guard, because the browser merges such
    clicks. The test now keeps the page open with a "204 No Content" answer and checks that the button is disabled.
  - Not tested: the button is usable again when the browser's Back button restores the page (`pageshow`)
- [x] Merged (PR #23) and deployed (2026-12-23, run 20261223.11), smoke test passed
