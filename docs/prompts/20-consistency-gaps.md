# Phase 20 – Close the consistency gaps

Read [`docs/OVERVIEW.md`](../OVERVIEW.md) and the analysis
[`docs/analysis/project-analysis-2026-11-15.md`](../analysis/project-analysis-2026-11-15.md) (findings D3, S4, C3, C4,
I7) first. This is the first step of the roadmap agreed on 2026-11-15 (20 consistency → 21 accounts in Application →
22 OAuth for MCP → 23 Azure operations → 24 caching).

## Goal
One rule, applied everywhere, with no exceptions a reviewer would have to ask about. Each item below is a place where
the project does something one way almost everywhere, and one feature does it differently.

## Learning focus
Consistency as a design property. When a pattern has an exception, a reader has to wonder whether the exception is on
purpose. Here none of them is.

## Today's state (2026-11-15)
| # | The rule | The exception |
|---|---|---|
| G1 | Every edit form, and every MCP tool that overwrites what was read, carries a concurrency token (`rowversion`): Product, Discount, Review moderation. | **Category** has no `RowVersion`. The admin in the browser and Claude through MCP can overwrite each other's change without noticing. |
| G2 | Nothing in the answers tells a stranger whether an e-mail address is registered (forgot password answers the same for every address). | **Login** answers an unknown address at once, but checks the password (about 100 ms) for a known one, so the response time tells. |
| G3 | Reads filter by owner in the query: `GetMyOrderAsync` and the order list use `o.Customer.UserId == userId` in SQL. | **Cancel by the customer** loads any order with its customer, lines and products, and only then compares the owner in memory. |
| G4 | The generic repository says what a read wants: a page, a list, a count, an existence check. | "One item" is written as `GetAsync(...)` followed by `Count == 0 ? … : found[0]`, in **9 places in 7 services**. The SQL fetches every matching row instead of `TOP 1`, and the intent has to be guessed. |
| G5 | The smoke test proves a new deployment works. | It checks only `/health/ready`. A broken view, route or MCP start-up would still pass. |

## Decisions
| # | Question | Proposal | Why |
|---|---|---|---|
| G1a | Category concurrency | A shadow `RowVersion` on `Category`, as on `Product`:<br>• `ICategoryRepository` with `GetForEditAsync` and `TrySetConcurrencyToken`;<br>• `UpdateCategoryRequest.ConcurrencyToken` (validated, required);<br>• a hidden field in the edit form;<br>• a conflict shows "changed by someone else, reload" and keeps the user's input and the old token, exactly as the product form does.<br>Migration **`AddCategoryRowVersion`** (only adds; SQL Server fills the column for existing rows). | The same pattern in the same places. |
| G1b | MCP | **New tool `GetCategory`** (with `concurrencyToken`), like `GetProduct`. `UpdateCategory` requires the token, and the server instructions name it. A Claude session that knows the old tool gets a clear validation error and reads first. | The same "read before you write" rule as for products. |
| G1c | Category delete | Unchanged: no token, like discount delete. | A delete confirms one specific thing, and the database refuses deleting a category that has products. The rule "a token where a form overwrites fields" holds. |
| G2 | Login timing | For an unknown address, verify the password against a fixed dummy hash (made once) before answering "invalid credentials". Then both paths cost about the same. | It is the standard counter-measure (Identity itself does not do it). The rate limit stays as the second line. |
| G3 | Customer cancel | `IOrderRepository.GetWithLinesForCustomerAsync(orderId, userId)`: the owner check is part of the query. Someone else's order stays "not found". | The same rule as the reads. Nothing is loaded for a guessed id. |
| G4 | One item | `IRepository<T>.FirstOrDefaultAsync<TResult>(selector, filter)`, which projects, is not tracked and runs `TOP 1`. The 9 places use it, and the fake implements it. | A read says what it wants. |
| G5 | Smoke test | Apart from `/health/ready`, two more checks:<br>• `GET /` must answer **200**;<br>• `POST /mcp` without a key must answer **401** (MCP on) or **404** (MCP off). A 500 or anything else fails the deployment. | `/` renders the layout, a view and catalog queries. `/mcp` proves the MCP part started. Neither needs a secret. |

## Build
1. **Application**:
   - `IRepository.FirstOrDefaultAsync` (G4) and its use in the 9 places;
   - `ICategoryRepository`;
   - `UpdateCategoryRequest` with token and validator;
   - `CategoryResponse.ConcurrencyToken`;
   - `CategoryService` (G1a);
   - `IOrderRepository.GetWithLinesForCustomerAsync` (G3).
2. **Infrastructure**:
   - `Repository.FirstOrDefaultAsync`;
   - `CategoryRepository`;
   - `CategoryConfiguration` `RowVersion` and the migration;
   - the dummy-hash check in `AccountService.LoginAsync` (G2);
   - `OrderRepository`.
3. **Web**: category edit form and controller (conflict message); `CategoryTools` (`GetCategory`, token on
   `UpdateCategory`); MCP server instructions.
4. **Pipeline**: smoke test (G5).
5. **Docs**: `architecture.md` (concurrency list, repository API), README (MCP tool list), `OVERVIEW.md`, Status.

## Tests
- Application:
  - category update: a stale token gives a conflict, a broken token gives a conflict;
  - the validator requires the token;
  - the fake's `FirstOrDefaultAsync`.
- Integration:
  - two admins edit the same category, and the second gets the conflict page with the current values;
  - MCP: `GetCategory` returns a token, `UpdateCategory` with a stale token is refused, and the tool list contains
    `GetCategory`;
  - a customer cannot cancel someone else's order (404 as before);
  - login with an unknown address still says "invalid" (behaviour unchanged).

  Timing itself is not asserted: a timing test is flaky. The code path is covered.
- Pipeline: the smoke test after the merge.

## Costs
None. One migration that only adds.

## Out of scope
Concurrency tokens for deletes and for customer block/unblock (a one-click action that sets a state, nothing typed is
overwritten). Phases 21–24.

## Status
Approved 2026-11-15. Built on branch `fix/consistency-gaps`, not committed yet.

- **Done**:
  - **G1**: `Category` `RowVersion` (migration `AddCategoryRowVersion`, which only adds); `ICategoryRepository` /
    `CategoryRepository`; token in the request, validator, response, edit form and controller; MCP `GetCategory` (new),
    `UpdateCategory` with a required `concurrencyToken`; server instructions. `UpdateCategory` is no longer marked
    `Idempotent`: the same call twice carries a stale token, as with `UpdateProduct`.
  - **G2**: in `AccountService.LoginAsync`, an unknown address is checked against a dummy hash made once with
    Identity's default hasher.
  - **G3**: `IOrderRepository.GetWithLinesForCustomerAsync`, used by the customer's cancel.
  - **G4**: `IRepository.FirstOrDefaultAsync`, used in all 9 places (Basket ×2, Catalog, Category – through
    `GetForEditAsync` –, OrderAdmin, Order, ProductImage, Review ×2).
  - **G5**: smoke test `GET /` → 200 and `POST /mcp` → 401/404, after `/health/ready`.
  - Docs: `architecture.md` (repository reads, concurrency rule, MCP tokens, login timing), README (tool list, smoke
    test), `OVERVIEW.md`.
- **Change against the plan**: on a conflict the category form keeps the user's input and the old token and says
  "changed by someone else, reload" – exactly like the product form, instead of showing the current values. The
  point of this phase is that both behave the same.
- **Tests**:
  - Application: category conflict (stale token, unreadable token without a save); the validator requires the token.
  - Integration:
    - browser: a conflict re-shows the form and keeps the other change;
    - MCP: `GetCategory` → `UpdateCategory`, a stale token is refused, `GetCategory` is in the agreed tool list
      (17 tools);
    - the existing test "a customer cannot cancel someone else's order" covers G3;
    - the existing login tests cover G2's behaviour (timing is not asserted).
- **To prove in the pipeline**: the new smoke test after the merge.
