# Phase 21 – Account rules in Application, Identity behind ports

Read [`docs/OVERVIEW.md`](../OVERVIEW.md) and the analysis
[`docs/analysis/project-analysis-2026-11-15.md`](../analysis/project-analysis-2026-11-15.md) (findings A1, C1) first.
Second step of the roadmap (20 consistency → **21 accounts** → 22 OAuth for MCP → 23 Azure operations → 24 caching).

## Goal
`Infrastructure/Services/AccountService` is 519 lines with five jobs: sign-in, two-factor, registration, deleting an
account, account e-mails. Its summary says "a thin wrapper around Identity", but half of it is **business rules**:
- an account with an open order cannot be deleted, and finished orders are anonymised;
- at most one account e-mail of a kind every 2 minutes;
- no reset e-mail for a blocked customer;
- a reset link confirms the address too;
- registration creates the user, the customer and the confirmation e-mail together.

These rules live in Infrastructure, use `AppDbContext` directly (around the repositories, decision 1), and can only be
tested through the slow integration tests. After this phase the rules are in **Application**, like every other use
case. Identity is behind small ports that do only Identity things, and the rules have fast unit tests.

## Learning focus
What "Clean Architecture" means when a framework (ASP.NET Core Identity) saves on its own:
- where the line between a rule and a framework call runs;
- how a transaction that spans Identity and the shop's tables is expressed without EF Core in Application;
- how the serializable isolation is kept.

## Today's state (2026-11-15)
`IAccountService` (17 methods), implemented by `Infrastructure/Services/AccountService` and used by 4 controllers. It
uses `UserManager`, `SignInManager`, `AppDbContext` (`Customers`, `Orders`, `Set<OutboxMessage>()`, `AuditEntry`), an
explicit transaction with the execution strategy (registration), and a `Serializable` transaction (deletion).

## Decisions
| # | Question | Proposal | Why |
|---|---|---|---|
| H1 | How to split the 17 methods | **Three interfaces, by job.**<br>• `ICredentialService` (Infrastructure): log in, the 2FA step, log out, refresh the sign-in, change the password. Pure `SignInManager`/`UserManager`, no shop rule.<br>• `ITwoFactorService` (Infrastructure): set-up, enable, recovery codes, reset, forget devices. Pure Identity, plus its security events.<br>• `IAccountService` (**Application**): register, profile, delete the account, resend the confirmation, confirm, forgot password, reset password – the shop's rules. | Each interface has one reason to change. The first two have nothing to test beyond Identity itself; the third holds the rules. |
| H2 | How Application reaches Identity | A port `IIdentityAccounts` (Infrastructure over `UserManager`/`SignInManager`) with the **small** operations the rules need:<br>• find by e-mail/id → an `AccountUser` (id, e-mail, confirmed, blocked, admin);<br>• create a customer user (role Customer only);<br>• check the password (with lockout);<br>• delete;<br>• confirm the e-mail with a token;<br>• reset the password with a token;<br>• sign in / sign out.<br>No Identity type crosses it. | The rules decide; the port only does. "Registration can never create an admin" stays guaranteed in the port: it has no parameter for a role. |
| H3 | One transaction across Identity and the shop | `IUnitOfWork.ExecuteInTransactionAsync(work, isolation, ct)`. Infrastructure runs `work` inside the execution strategy and a transaction with that isolation. It commits only on a successful `Result`; on failure it rolls back and clears the change tracker. Registration uses the default, deletion `Serializable` (as today, with the reason in the comment). | Application states **that** something is one transaction; Infrastructure knows **how** (retry strategy, `BeginTransaction`, `ChangeTracker.Clear`). The comment about the key-range lock stays where the query is. |
| H4 | The queries the rules need | Through repositories, no `AppDbContext`:<br>• `IRepository<Customer>` (find by user id);<br>• `IOrderRepository.GetForCustomerAsync(userId)` – tracked, for anonymising;<br>• `IRepository<OutboxMessage>.ExistsAsync` (the 2-minute throttle). | Decision 1, now without an exception. |
| H5 | Security events (account deleted, password reset) | A port `ISecurityEvents.Record(action, entityType, entityId, actor)`. Infrastructure adds the `AuditEntry` to the same unit of work, so it is saved in the same transaction. The two-factor events stay in `ITwoFactorService` (Infrastructure). | `AuditEntry` is an Infrastructure type (decision of Phase 15); the rule "a deletion is recorded" belongs to the use case. |
| H6 | Names and callers | The controllers get the interface they need (`ICredentialService` / `ITwoFactorService` / `IAccountService`). URLs, views, texts and behaviour stay **exactly** the same. | A pure refactoring: the existing integration tests (accounts, 2FA, remember device, reset, deletion, audit) must pass unchanged – they are the safety net. |

## Build
1. **Application**:
   - `IAccountService` (rules only) and `AccountService` (`internal sealed`, the moved rules);
   - ports `IIdentityAccounts`, `ISecurityEvents`, `AccountUser` (record);
   - `IUnitOfWork.ExecuteInTransactionAsync`;
   - `IOrderRepository.GetForCustomerAsync`;
   - `ICredentialService` and `ITwoFactorService` (interfaces only).
2. **Infrastructure**:
   - `CredentialService`, `TwoFactorService` and `IdentityAccounts` (out of today's class);
   - `SecurityEvents`;
   - `AppDbContext.ExecuteInTransactionAsync`;
   - `OrderRepository.GetForCustomerAsync`;
   - the old `Services/AccountService` is deleted;
   - DI.
3. **Web**: the 4 controllers ask for the right interface. Nothing else.
4. **Docs**: `architecture.md` (accounts, Identity ports, transactions), `OVERVIEW.md`, Status.

## Tests
- **Application, new and fast**, with fakes of the ports:
  - registration: a display name that is not allowed writes nothing; a taken e-mail; the confirmation e-mail is
    queued in the same transaction;
  - deletion: refused with an open order; finished orders are anonymised; refused for the admin; a wrong password;
    the security event;
  - throttle: no second e-mail within 2 minutes, but one after;
  - forgot password: nothing for an unknown address, a blocked customer or the admin;
  - reset: confirms the address; a wrong token leaves no security event behind.
- **Integration:** all existing tests unchanged, plus one for `ExecuteInTransactionAsync` (a failed `Result` rolls
  back the Identity user and the customer).
- **Architecture:** the layer tests already guarantee that Application has no EF Core. `AppDbContext.Orders` is used
  only by today's `AccountService`, so it disappears. `AppDbContext.Customers` stays: three Infrastructure services
  (claims, account e-mail content, customer directory) join the shop's table with Identity's in one query, which is
  exactly what it is for.

## Costs
None. No migration.

## Out of scope
OAuth for MCP (Phase 22). 2FA for customers. Any change of behaviour or text.

## Status
Approved 2026-11-15. Built on branch `refactor/account-rules-to-application`, not committed yet.

- **Done**:
  - Application:
    - `IAccountService` (7 methods) + `Services/AccountService` (internal) with the rules;
    - `ICredentialService` and `ITwoFactorService` (interfaces; the 2FA methods are shorter now: `GetSetupAsync`,
      `EnableAsync`);
    - ports `IIdentityAccounts` and `ISecurityEvents`, and the types `AccountUser` and `PasswordCheck`;
    - `IUnitOfWork.ExecuteInTransactionAsync` – one non-generic method: registration hands the new user id out through a
      local variable, which the retrying strategy assigns again on every attempt;
    - `IOrderRepository.GetForCustomerAsync`.
  - Infrastructure:
    - `Services/CredentialService`, `Services/TwoFactorService`, `Identity/IdentityAccounts`, `Auditing/SecurityEvents`;
    - `AppDbContext.ExecuteInTransactionAsync`, which commits only on success and clears the change tracker on a
      failure;
    - `OrderRepository.GetForCustomerAsync`;
    - `TwoFactorKeys.AuditEntityId` (shared by both 2FA-related services);
    - `AppDbContext.Orders` removed; the old `Services/AccountService` deleted.
  - Web: the 4 controllers ask for the interface they need. URLs, views and texts are unchanged.
- **Change against the plan, small and on purpose**: the reset now writes its security event in a save of its own
  **inside the transaction** (password, confirmed address and event: all or nothing). It used to rely on `UserManager`
  saving the whole context, and detached the event by hand after a wrong token. The result is the same; the rule is
  now visible.
- **Tests**:
  - Application: `AccountServiceTests` (18):
    - registration: one transaction, a display name that is not allowed, a taken e-mail, Identity refusing the user;
    - deletion: anonymised, `Serializable`, open order, wrong password, locked out, admin;
    - throttle before and after the 2 minutes;
    - no e-mail for an unknown address, a blocked customer or the admin;
    - confirming twice;
    - reset: confirms the address and records the event; a wrong token changes nothing;
    - the profile.
  - Integration: `UnitOfWorkTransactionTests` (2) – a failed `Result` rolls back the Identity user **and** the customer,
    and nothing stays pending; success commits both.
  - **All existing integration tests pass unchanged** (no existing test file was touched), twice.
