# Phase 44 – When something fails half-way

## Goal
Five places where a failure in the middle leaves the wrong state, or tells the user the wrong thing. Found by a review of
the whole code (2026-12-23) and checked against the code before planning.

| # | What happens today |
|---|---|
| 1 | A customer deletes the account while the outbox sends their e-mail. Saving "sent" fails, the change stays in the `DbContext`, and every later save of the round fails with it: other customers get their e-mail twice. |
| 2 | The connection breaks during the commit. EF Core runs the work again, although the order is already saved: the basket is empty now, and the customer reads "Your basket is empty" after a successful order. |
| 3 | Password change, authenticator reset and "forget devices" save first and end the OAuth connections afterwards. If the second step fails – closing the browser is enough, it cancels the request – a connected app keeps its access. |
| 4 | Turning 2FA on, new recovery codes, the reset and "forget devices" ignore Identity's answer. A refused change looks like a success, with an empty list of recovery codes. |
| 5 | Blocking a customer saves the lockout first and ends the sessions afterwards, without checking the answer: the customer can be blocked and still signed in. Found while building, added by the owner. |

## Learning focus
- **A failed save does not clean up after itself**: EF Core keeps the change and tries it again with the next save.
- **A commit has three outcomes**: done, not done, and *no answer*. After the third only the database knows; a retry must
  ask before it repeats the work.
- **"First A, then B" is two outcomes**, unless both are in one transaction.
- **A result nobody reads is a hidden failure.**

## Decisions
| # | Decision | Why |
|---|---|---|
| F1 | `IOutboxRepository.Forget(message)` stops tracking the one message that could not be saved. | `ChangeTracker.Clear()` would forget the other claimed messages too: their "sent" would never be saved, and all of them would go out twice. |
| F2 | `ExecuteInTransactionAsync` gets an optional `isCommitted` question. It is asked only on a retry after a commit without an answer; "yes" returns the first result. | The same idea as EF Core's `verifySucceeded`. Only the use case knows what proves it happened. A marker table would work for all without a question, but costs a migration, a write per transaction and a clean-up. |
| F3 | Asked by: checkout, both cancels, registration, account deletion, password change. | One simple query each. |
| F4 | Password change, authenticator reset, "forget devices" and block / unblock run in `ExecuteInTransactionAsync`; the cookie is renewed after the commit. | Password reset already does it this way. A cookie cannot be rolled back, so it comes last. |
| F5 | A refused Identity change is a failed `Result` (`CommonErrors.ConcurrencyConflict`) when somebody else changed the user, otherwise an exception. Turning 2FA on and making its codes are one transaction. | The first is expected (two tabs), the second is a bug that must be seen. 2FA without recovery codes could lock the admin out. |

## Build
1. Tests first; each must fail for the right reason. `DatabaseFaults` (TestSupport): an EF Core interceptor that breaks
   the database at a chosen moment, only for the test that asked for it.
2. Application: `IUnitOfWork`, `IOutboxRepository`, `OutboxProcessor`, `CheckoutService`, `OrderService`,
   `OrderAdminService`, `AccountService`.
3. Infrastructure: `AppDbContext`, `OutboxRepository`, `CredentialService`, `TwoFactorService`, `CustomerDirectory`.
4. Docs: `architecture.md`, `testing.md`, `OVERVIEW.md`, ADR 0003.

No migration, no new setting, no Azure resource.

## Not in this phase
- **Password reset and the assistant's daily counter** do not ask `isCommitted`. After a commit without an answer the
  reset says "link not valid" although the new password works, and one message may be counted twice. Rare and harmless.
- A rate limit on the search, "add 20 pieces" for the stock, a second environment: separate decisions.

## Status
- [x] Approved by the owner (2026-12-23)
- [x] Built (branch `fix/failure-paths`): 17 of the 18 new integration tests and one new unit test failed before the fix, for the
  expected reason; all five test projects pass, integration and browser tests twice
- [x] Merged (PR #18) and deployed (2026-12-23, run 20261223.2), smoke test passed
