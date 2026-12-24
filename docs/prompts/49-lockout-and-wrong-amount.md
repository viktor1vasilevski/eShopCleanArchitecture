# Phase 49 – Two rules that do not hold to the end

## Goal
Two bugs found by a review of the whole code (2026-12-23) and checked against the code before planning.

| # | What happens today |
|---|---|
| 1 | Five wrong codes lock the admin's account for 15 minutes, but a **recovery code** still works: Identity checks the lockout for the authenticator code and not for a recovery code. The right one signs in and resets the counter, so the lockout does not limit guessing them, although a comment and `docs/architecture.md` say so. The risk is small: the password is needed first and the codes are random. |
| 2 | PayPal took **another amount** than the order's. The shop logs an error and saves nothing, so the payment stays `Started`: every sweep asks PayPal again and logs the same error, the order keeps its stock, and the order page shows neither the problem nor the transaction. Cancelling the order gives the stock back, but the error goes on. |

## Learning focus
- **A framework's rule has edges**: "lockout is on" does not mean that every way in asks for it.
- **An error that is only logged is not a state.** What a person must solve has to be saved, or the program finds it again
  and again.

## Decisions
| # | Decision | Why |
|---|---|---|
| R1 | `CredentialService` checks the lockout before it tries a recovery code. | The same answer as for the authenticator code. A code tried while locked is not used up. |
| R2 | A new final `PaymentStatus.NeedsReview`, saved with PayPal's transaction id. The order stays `AwaitingPayment`. | The background work looks only at `Started` and `RefundPending`, so it stops asking, and the error is logged once. |
| R3 | **A person decides; no automatic refund.** The admin's order page says what to do: look at the transaction at PayPal, cancel the order, send the money back by hand – as for a refused refund. | The shop does not know why the amount differs, and refunds the order's amount, which is exactly the number that is wrong here. It should never happen: the shop sets the amount itself. |
| R4 | The customer reads "We are looking into it" and cannot pay again. | A second payment would make it worse. |
| R5 | The amount taken is not stored, only the transaction id. | PayPal shows it. A column would cost a migration for a case that should never happen. |
| R6 | The e-mail about the cancelled order says that the amount did not match and the money will be sent back. | Found while building: it said "Nothing will be charged". |

## Build
1. Tests first; each must fail for the right reason.
   - Integration: a locked admin cannot sign in with a right recovery code, and the code is not used up.
   - Domain: another amount or currency → `NeedsReview` with the transaction id; also for an order cancelled meanwhile.
   - Application: the error is logged once; the next sweep does not ask the provider; the customer cannot start again;
     a cancel gives the stock back and asks for no refund.
   - Integration: the admin's and the customer's order page.
2. Domain: `PaymentStatus`, `Payment`, `Order`.
3. Application: `PaymentCollector`, `PaymentService`.
4. Infrastructure: `CredentialService`.
5. Web: the admin's order page, `_OrderPayment` and the pay button.
6. Docs: `architecture.md`, `OVERVIEW.md`, ADR 0019.

No migration (the status is a number, and the index of unfinished payments does not change), no new setting, no Azure
resource.

## Not in this phase
- **Dependabot**: its own branch. Its branches (`dependabot/…`) must also start the pipeline, or their PRs stay blocked.
- **Who is registered can be found out** through the registration ("e-mail taken") and a locked account at the sign-in. A
  known gap: it needs another registration flow.

## Status
- [x] Approved by the owner (2026-12-23)
- [x] Built (branch `fix/lockout-and-wrong-amount`). All five test projects passed, the integration and browser tests twice
- [x] Merged (PR #29) and deployed (run 435) on 2026-12-24
