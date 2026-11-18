# 0007 – Transactional outbox, sent by the web app itself

**Status:** Accepted, Phase 7; claim and lease in Phases 12–13; account e-mails in Phase 14.

## Context
Placing, shipping or cancelling an order sends an e-mail. Sending inside the use case risks "order saved, e-mail
lost" or "e-mail sent, order rolled back". eShopAzure solves it with outbox → Service Bus → Azure Function.

## Decision
- The use case adds an **`OutboxMessage`** in the same unit of work as the order change (`OrderEventRecorder`): one
  `SaveChanges`, one transaction.
- A **`BackgroundService` in the web app** (`BackgroundWorkService` → `OutboxProcessor`) sends it through
  `IEmailSender` (`AcsEmailSender` in Azure, `LogOnlyEmailSender` locally). No Service Bus, no Functions.
- **Claim before send**: one SQL statement with `UPDLOCK, READPAST, ROWLOCK` takes due rows and writes a 2-minute
  lease, so two instances never send the same message. A send starts only while enough lease is left (30 s timeout).
- At-least-once: state saved after each message; exponential back-off, given up after 10 attempts. Retention: sent 30
  days, failed 90 days.
- Account e-mails store only the kind and the user id; the token is made **at send time** and never stored.

## Consequences
- "Order without e-mail" and "e-mail for an unsaved order" are impossible.
- On the free plan the app sleeps; e-mails wait until it wakes – nothing is lost.
- A crash between "sent" and "saved as sent" repeats one e-mail.
- A given-up message has no re-send path yet (open follow-up, plan 26).

## Alternatives
- **Send directly in the use case** – the two failure cases above.
- **Service Bus + Function** (eShopAzure) – the same guarantee with a distributed system and more cost.

## Links
[`architecture.md`](../architecture.md) §3 "Order e-mails", [`07-order-emails.md`](../prompts/07-order-emails.md),
[`12-review-fixes.md`](../prompts/12-review-fixes.md), [`13-second-review-fixes.md`](../prompts/13-second-review-fixes.md).
