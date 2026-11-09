# Phase 7 â€“ Order e-mails (outbox + background sender)

Read [`docs/OVERVIEW.md`](../OVERVIEW.md) first (decision 3). Phases 1â€“6 are done.

## Goal
When an order is **placed**, **shipped** or **cancelled**, the customer gets an e-mail â€“ without the web request waiting
for it, and without the e-mail being lost if sending fails for a while.

## Learning focus
- **Transactional outbox**: the order change and its "send an e-mail" message are saved in **one** `SaveChanges`.
  A `BackgroundService` sends the e-mails afterwards. No "order saved, e-mail lost".
- The monolith version is deliberately simpler than eShopAzure (outbox â†’ Service Bus â†’ Azure Function â†’ e-mail):
  here the **web app itself** sends the e-mail from the outbox. Same guarantee, no distributed system.
- At-least-once delivery, back-off, giving up after a limit.

## Costs
None locally (a log-only sender). Real e-mails need Azure Communication Services â€“ created in Phase 8 (cost noted there).

## Decisions (approved 2026-11-09)
| # | Question | Proposal | Why |
|---|---|---|---|
| 1 | Outbox | Table `OutboxMessages` in `AppDbContext` (id, type, JSON payload, occurred, next attempt, sent, attempts, last error, failed). Written by an `OrderEventRecorder` in the **same unit of work** as the order change (checkout, ship, cancel â€“ customer or admin). No message for *Delivered*. | One transaction: the order and its message exist together or not at all. |
| 2 | Payload | Order id and number, event type, the customer's e-mail and display name, total. Personal data: never logged. | The sender needs no further queries. |
| 3 | Sender | `OutboxProcessor` (Application, unit-testable) run by a `BackgroundService` every few seconds: due messages â†’ compose subject/body â†’ `IEmailSender` â†’ mark sent. | Small, testable; the hosted service only loops. |
| 4 | Failures | A failed send stays in the outbox with back-off (2, 4, 8 â€¦ s, max 5 min). After **10** attempts it is marked failed (kept for inspection, logged as an error) and no longer retried. | Never lost silently, never blocks the others. |
| 5 | Duplicates | At-least-once: if the app stops between sending and saving "sent", the e-mail is sent again. Documented, accepted. | Losing an e-mail is worse than a rare duplicate. |
| 6 | E-mail sender | `IEmailSender` with `LogOnlyEmailSender` (logs the subject only, no address) when `Email:Endpoint` is not set â€“ locally and in tests. `AcsEmailSender` (Azure Communication Services, `DefaultAzureCredential`) when it is â€“ used from Phase 8. | Cloud-ready code now; no mail and no secrets locally. |
| 7 | Account deletion | Unsent messages of a deleted customer are deleted with the account (they contain the address). | Personal data. |

## Build
1. **Domain**: `Entities/OutboxMessage` (`Create`, `MarkSent`, `MarkFailed` with back-off, `GiveUp`).
2. **Application**: `OrderEventRecorder` (used by checkout, `OrderService.CancelAsync`, `OrderAdminService` ship/cancel),
   `IOutboxProcessor` + `OutboxProcessor`, `OrderEmailComposer`, `IEmailSender`, `IOutboxRepository` (due messages).
3. **Infrastructure**: `OutboxMessageConfiguration` (filtered index on unsent rows), `OutboxRepository`,
   `OutboxBackgroundService`, `LogOnlyEmailSender`, `AcsEmailSender` (`Azure.Communication.Email`), options `Email`,
   `Outbox:PollInterval`; migration **`AddOutbox`**.
4. **Tests**: domain (back-off, give up); application (processor with fakes: sends and marks, failure â†’ retry later,
   gives up after 10, one failure does not block others; composer texts); integration (checkout writes order + outbox
   row in one commit; ship / cancel add messages; the background service sends them through a capturing sender).

## Out of scope
HTML templates, unsubscribe, SMS, an admin page for failed messages, the Azure Communication Services resource (Phase 8).

## Done when
Placing, shipping and cancelling an order each produce exactly one e-mail (log-only locally); a failing sender loses
nothing; 0 warnings; all tests pass (integration twice); the pipeline is green.

## Status
- 2026-11-09: plan written and **approved** together with Phase 6.
- 2026-11-09: code done. Build 0 warnings; Domain 99, Application 80, integration 76 tests green (integration twice).
  Migration `AddOutbox` (table `OutboxMessages`, filtered index on due rows, FK to `Customers` with cascade).
- 2026-11-09: pushed as `7d02205`; pipeline run #273 green. **Phase done.**

### Differences from the plan
| What | Why |
|---|---|
| Unsent (and sent) messages of a deleted account go by an FK **cascade** from `Customers`, not by code | Plain monolith: the database does it in the same delete; nothing to forget. |
| `ICustomerDirectory.GetContactAsync(customerId)` | The recorder needs the e-mail address (Identity) for a customer id; one JOIN. |
| `OrderEventMessage` / `EmailMessage` live in `Application/Messaging` (no separate Contracts project) | One app produces and consumes them; eShopAzure needed a shared project for the Functions app. |
| Integration tests replace `IEmailSender` with `CapturingEmailSender` and poll every 200 ms | The real background service runs end to end; waits use a timeout, never a fixed sleep. |
