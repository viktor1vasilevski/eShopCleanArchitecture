# Phase 15 – Audit trail

Read [`docs/OVERVIEW.md`](../OVERVIEW.md) first. Phases 1–14 are done. Part C of Phase 10 (audit trail) was postponed
with decisions C1–C8 open; this phase takes them up again. The admin's second factor, planned together with it at
first, is its own phase now ([`16-admin-2fa.md`](16-admin-2fa.md)), at the owner's request.

## Goal
**Who changed what, when, and through which door** (admin page, MCP/Claude, customer, background) – for every change to
the shop's data and for the security events Identity saves, recorded in the same transaction as the change, and
readable by the admin.

## Learning focus
- An audit trail as a by-product of the unit of work (EF `SaveChangesInterceptor`), not as code in every service.
- What an audit trail must **not** contain (personal data) and what it cannot see (database cascades, bulk SQL).

## Today's state (2026-11-13)
- `Entity` has `CreatedAtUtc` / `UpdatedAtUtc`, filled by `AuditInterceptor` – *when*, never *who*.
- The MCP principal already carries `auth_method = mcp` "for a later audit trail" (Phase 11, M3).
- Admin use cases take no user id; there is no `ICurrentUser`.
- Changes the audit interceptor would **not** see: the outbox's `ExecuteDelete`/claim `UPDATE`, the database cascades
  of an account deletion, and everything Identity saves (`AppUser` is not an `Entity`: block/unblock, passwords).

## Parts (branch `feature/audit-trail`, made from `feature/password-reset-email-confirmation`)
| Part | Topic |
|---|---|
| A | Audit trail: table, interceptor, `ICurrentUser`, retention |
| B | Admin "Activity" page + "History" links |
| C | Security events (block/unblock, account deleted, password reset), docs |

## Decisions
| # | Question | Proposal | Why |
|---|---|---|---|
| A1 | Soft delete (was C1) | **No.** | Unchanged reasoning of Phase 10: it breaks unique indexes and foreign keys and fights account deletion; "hidden", "rejected", "cancelled" already exist as domain states. The audit trail answers "who deleted it". |
| A2 | Where it lives | Table `AuditEntries`, written by a new `AuditTrailInterceptor` in the **same `SaveChanges`** (one transaction). Class `AuditEntry` in **Infrastructure**, read through an Application interface `IActivityLog`. | Like the outbox: the change and its record exist together or not at all. It is a log of the persistence layer, not a domain concept; in Domain it would have to obey the rich-entity rules for nothing. |
| A3 | Columns | id, UTC time, actor user id (nullable), actor kind (`Admin` / `Customer` / `System`), channel (`Web` / `Mcp` / `Background`), action (`Added` / `Modified` / `Deleted`, then C's events), entity type, entity id, changes, trace id. | The channel answers "was it me in the browser or Claude?". The trace id leads to the request in Application Insights. |
| A4 | Values? (was C3) | **(a) approved:** property **names** for every change, **old → new values only for an allow-list of non-personal properties**: product price, stock, active; order status; discount value, dates, enabled; review status. | Answers the real question ("who set the price to 1.00?") without copying names, addresses or review texts into a second table that account deletion would have to clean. |
| A5 | Which entities (was C4) | Every `Entity` **except** `OutboxMessage`, `Basket`, `BasketItem`. | Technical or high churn: every e-mail and every "add to basket" would be a row. |
| A6 | Who (was C5) | `ICurrentUser` (Application): user id, actor kind, channel. Web implements it from `HttpContext.User` (role, `auth_method`); no request → `System` / `Background`. | Application and Infrastructure stay free of ASP.NET Core; the layer tests keep it so. |
| A7 | Account deletion (was C6) | Entries of the deleted user keep their row, the **actor id becomes `NULL`** (foreign key to `AspNetUsers`, `ON DELETE SET NULL` – in the same delete). | Accountability stays ("a deleted account did this"), the personal link goes – and the database does it, nothing to forget. |
| A8 | Retention | **(a) approved:** 1 year, deleted once a day by a background service, in batches. | An audit log grows with every change; a dev shop does not need more than a year. |
| A9 | Blind spots | Documented, not fixed: database cascades (account deletion → reviews, basket) and bulk SQL do not pass the change tracker. The account deletion gets **one explicit event** instead (C). | Making EF load every cascaded row just to log it would change the deletion's design (Phase 5). |
| B1 | Page (was C7) | Admin **"Activity"**: paged, newest first, filters entity type, entity id, actor, channel, date range. A **"History"** link on the product, category, discount and order pages, and an "Activity" link on the customer page, open it filtered. | One page, reused – cheaper than a history box on every page; a filter by channel answers "what did Claude do today?". |
| B2 | MCP | No new tool. | The tool list is fixed by `McpConventionTests`; a read tool can come later. |
| C1 | Security events | Explicit entries (Identity saves them, the interceptor cannot see them): customer **blocked / unblocked**, **account deleted**, **password reset**. | Exactly the changes that matter for security. 2FA events come with Phase 16. |
| C2 | Not | Sign-ins and failed sign-ins. | Volume, and they are already in the logs/telemetry; the audit trail is about changes. |

## Build
1. **Application**: `Auditing/` – `ICurrentUser`, enums (actor kind, channel, action); `IActivityLog` (read, paged
   with filters), request and response.
2. **Infrastructure**: `AuditEntry` + configuration (indexes on time; entity type + id; actor), `AuditTrailInterceptor`
   (after `AuditInterceptor`), allow-list (A4), retention service, migration **`AddAuditTrail`**; events in
   `CustomerDirectory.SetBlockedAsync`, `AccountService.DeleteCustomerAsync` and `ResetPasswordAsync`.
3. **Web**: `HttpCurrentUser`; admin page Activity (+ menu item); History links.
4. **Docs**: `architecture.md` (audit trail), `OVERVIEW.md` roadmap 15.

## Tests
- **Integration**:
  - an admin price change → one `Modified` entry with `Price` 10.00 → 12.00, the admin's id, channel `Web`;
  - the same through MCP → channel `Mcp`; a customer's checkout → actor kind `Customer`; the outbox → **no** entry;
  - a review text change → property name `Text`, **no value**; a failed save → **no** entry (also not later);
  - account deletion → actor id `NULL` on the customer's entries, one "account deleted" event; block, unblock and
    password reset → their events;
  - retention deletes entries older than a year only; the Activity page filters, and is for the admin only.

## Costs
None. More rows in Azure SQL (well inside the free 32 GB).

## Out of scope
Soft delete (A1), values of personal fields (A4), sign-in history (C2), an MCP tool for the activity log (B2), alerts on
security events, the admin's second factor (Phase 16).

## Done when
Every change to an audited entity and every security event has an entry with actor, channel and trace id, in the same
transaction; the admin can read it. 0 warnings, all tests green, integration tests twice; docs and this Status
updated. No commit or push by the assistant.

## Status
- 2026-11-13: plan written (together with the admin's 2FA), waiting for approval.
- 2026-11-13: the owner asked for the **audit trail first**; 2FA moved to Phase 16. A4 and A8: the recommendations (a)
  (the owner did not choose otherwise). Approved – code started.
- 2026-11-13: **Parts A–C done in code** on `feature/audit-trail`, **not committed**. Migration **`AddAuditTrail`** (one
  table, FK to `AspNetUsers` `ON DELETE SET NULL`, three indexes). Build 0 warnings (`--no-incremental`); 26
  architecture + 108 domain + 204 application tests, 160 integration tests **twice** – green.
  - Application: `Auditing/` (`AuditActorKind`, `AuditChannel`, `AuditAction`), `ICurrentUser`, `IActivityLog`,
    `ActivityListRequest`, `ActivityEntryResponse` / `AuditChange`; `CustomerSummaryResponse.CustomerId`.
  - Infrastructure: `AuditEntry` + configuration, `AuditTrailInterceptor` (owned value objects compared before/after),
    `AuditAllowList`, `SystemCurrentUser` (default actor), `ActivityLog`, `AuditTrailCleanup` + `AuditRetentionService`
    (`AuditTrail:Retention` 1 year, `CleanupInterval` 1 day); events in `CustomerDirectory.SetBlockedAsync`,
    `AccountService.DeleteCustomerAsync` and `ResetPasswordAsync`.
  - Web: `HttpCurrentUser`, admin page **Activity** (menu, filters, pager, "Open" / "History" per entry), "History" in
    `_AuditInfo` (product, category, discount edit pages) and on the order page, two links on the customer page.
  - Tests: integration `AuditTrailTests` (10) and one in `McpTests` (channel `Mcp`).
  - **Found by a test, fixed:** for a **concurrency conflict** EF Core does not call the interceptor's
    `SaveChangesFailed` – the failed save's entries stayed in the change tracker and the next save of the same context
    would have written them. Now `AppDbContext` drops them from its `SaveChangesFailed` **event** (raised for every
    failure). Checked: the test fails without it.

### Differences from the plan
| What | Why |
|---|---|
| Actor kind **`Anonymous`** besides Admin / Customer / System | Registration and the forgot/reset pages run in a request without a signed-in user; "System" would be wrong. |
| The account deletion's actor id becomes `NULL` by the **database** (`ON DELETE SET NULL`), not by code | Same transaction, nothing to forget – like `Orders.CustomerId`. |
| The password reset event is written by the **same** `SaveChanges` as the new password (added before `ResetPasswordAsync`, detached if it fails) | One transaction for the change and its record, as for everything else. |
| Customer page: "What this customer changed" (by actor) and "Account history" (blocked, deleted, reset) | Both questions are useful; for the second the summary needed the `Customer` id. |
| No new Application unit tests | Application only got interfaces and types; the logic is in Infrastructure and is tested end to end. |
| **Not checked in a browser**: the Activity page's look (layout on a phone) | The owner looks at it (`/Admin/Activity`). |

### Owner
1. Look at `/Admin/Activity` locally (the migration runs by itself in Development): change a price, look again.
2. Commit and push; open the PR. The branch is made from `feature/password-reset-email-confirmation` – merge that PR
   first (or this PR contains both).
