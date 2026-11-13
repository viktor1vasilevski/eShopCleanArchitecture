# Phase 14 – Password reset and e-mail confirmation

Read [`docs/OVERVIEW.md`](../OVERVIEW.md) first. Phases 1–13 are done. The analysis of 2026-11-13 named these two the
biggest functional gaps; Phase 13 (D1) postponed e-mail confirmation to its own phase.

## Goal
- A customer who forgot the password can set a new one through a link sent by e-mail.
- A new customer confirms the e-mail address before the first order, so the shop does not send order e-mails to an
  address nobody owns – and an account cannot take stock with somebody else's address.

## Learning focus
- **Security tokens are secrets**: where they may exist (e-mail, browser) and where not (database, logs, traces).
- **No user enumeration**: "forgot password" answers the same whether the address exists or not.
- The outbox for a second kind of message, whose content is **built at send time** instead of being stored.
- ASP.NET Core Identity's token providers (data protection, lifespan, security stamp).

## Today's state (measured 2026-11-13)
- Build 0 warnings; tests 26 architecture, 108 domain, 188 application, 137 integration – green (integration twice).
- Identity already has `AddDefaultTokenProviders()` and `RequireUniqueEmail`; the `AspNetUsers.EmailConfirmed`
  column exists (the seeded admin has `true`, every customer `false`). **No migration is expected.**
- Outbox: `OutboxMessage` (FK to `Customers`, cascade), `OutboxProcessor.Compose` is a static switch over the type,
  `OrderEventMessage` stores the address and the name in the payload.
- `LogOnlyEmailSender` logs the subject only – locally nobody can see a link.

## Parts (branch `feature/password-reset-email-confirmation`, one commit per part)
| Part | Topic | Commit |
|---|---|---|
| A | Account e-mails through the outbox, token made at send time | `Send account e-mails through the outbox` |
| B | E-mail confirmation (register, confirm, resend, checkout needs it) | `Confirm the e-mail address before the first order` |
| C | Forgot / reset password | `Let customers reset a forgotten password` |
| D | Azure setting, docs | `Configure the public URL and document account e-mails` |

## Decisions
| # | Question | Proposal | Why |
|---|---|---|---|
| D1 | Where does the token live? | **(a) recommended:** the outbox payload holds only `{ kind, userId }` (`AccountEmailMessage`); the processor asks Identity for a **fresh token when it sends**, and reads the address then too. **(b)** token in the payload, payload cleared after sending. **(c)** send directly in the request, no outbox. | (a) The token never exists in the database, not even for a failed message kept 90 days – nothing to clear, nothing to leak. The payload has no personal data at all. A retry makes a new token (fine: each is valid until it expires). (b) leaves the token at rest until sent. (c) loses retries, and the request's duration would tell whether the address exists (enumeration by timing). |
| D2 | What needs a confirmed address? | **(a) recommended:** only **checkout**. Sign-in, basket and reviews stay open. A banner on the basket/checkout page with "send the link again". **(b)** sign-in itself (`RequireConfirmedEmail`). | Only orders send e-mails to the address and take stock – the abuse Phase 13 D1 is about. (b) locks a customer out of their own account because of a lost e-mail. |
| D3 | Existing customers (`EmailConfirmed = false`) | **(a) recommended:** stay unconfirmed; they confirm before their next order (same banner). **(b)** a migration marks them confirmed. | Honest: nobody confirmed them. It is dev data; (b) would write a lie into the database. |
| D4 | Token lifespans | Reset **1 hour**, confirmation **3 days** (own token provider for the reset, `DataProtectionTokenProviderOptions` per provider). Identity's default is 1 day for both. | A reset link is a key to the account – short. A confirmation link only proves the mailbox – may wait over a weekend. |
| D5 | Enumeration | "Forgot password" and "send the link again" always answer *"If an account exists for this address, we sent an e-mail."* Nothing is queued for an unknown address, the admin, or a blocked customer. | The page must not tell who is a customer. **Known gap, out of scope:** registration still says "e-mail taken" (fixing that needs a different registration flow). |
| D6 | Throttling | Per IP: the existing `auth` policy. Per account: no new account e-mail of the same kind while one is waiting or was sent less than **2 minutes** ago (one count in the outbox). | The IP limit alone lets one person flood somebody else's inbox from many IPs. |
| D7 | After a reset | Identity's `ResetPasswordAsync` changes the security stamp → every other session ends (≤ 5 min, Phase 12). The lockout is **not** lifted: a blocked customer stays blocked, a 15-minute lockout runs out by itself. A reset also confirms the e-mail (the link proved the mailbox). | A reset must never be a way around "blocked". |
| D8 | Links without an HTTP request | New setting **`Shop:PublicBaseUrl`** (e.g. `https://app-…azurewebsites.net`), required outside Development/Testing. Web implements `IAccountLinks` with `LinkGenerator` (routes stay in Web); Bicep sets the value from the app's host name. | The background service has no request to take the host from; the `Host` header is not to be trusted anyway. |
| D9 | Tokens in URLs | The link is `GET /Account/ResetPassword?userId=…&token=…`; the page puts both into hidden fields and the POST carries them. Check that no trace, log or `Referer` carries the token: ASP.NET Core instrumentation redacts `url.query` (to be **verified** with a test, not assumed); the page loads nothing from other origins (`Referrer-Policy` already strict). | A token in a log is as good as the password. |
| D10 | Seeing the link locally | **(a) recommended:** `LogOnlyEmailSender` logs the **body** too, **only in Development** (Testing and Production: subject only, as today). **(b)** an SMTP catcher container (smtp4dev) and an SMTP sender. | (a) is one `if`; local data only. (b) is a new dependency for a learning shortcut. |
| D11 | Admin | Out of this phase: forgot password for the admin address queues nothing (D5), because the outbox belongs to `Customers` (FK). The admin's password stays with the seeding / Key Vault. | Admin recovery belongs with 2FA (next phase in the roadmap discussion). |

## Build
1. **Application**
   - `Messaging/AccountEmailMessage` (`Kind` = `ConfirmEmail` | `ResetPassword`, `UserId`), `AccountEmailKind` (no `0`).
   - `IAccountEmailContent` (Infrastructure implements: address + fresh token for a user, `null` if the user is gone,
     blocked or already confirmed) and `IAccountLinks` (Web implements).
   - `AccountEmailComposer` (texts); `OutboxProcessor.Compose` becomes async and handles both types; a message whose
     user is gone is **skipped** (marked sent, outcome `skipped`, own metric value).
   - `IAccountService`: `ConfirmEmailAsync`, `ResendConfirmationAsync`, `RequestPasswordResetAsync`,
     `ResetPasswordAsync`; validators for the new requests; errors `AccountErrors.InvalidToken`,
     `OrderErrors.EmailNotConfirmed` (code not `Basket.`, so the checkout page shows it).
   - `CheckoutService`: refuse an unconfirmed customer before anything else is loaded (`ICustomerDirectory`).
2. **Infrastructure**: `AccountService` (register queues the confirmation in the **same transaction** as the user and
   the customer), `AccountEmailContent`, a reset token provider with its own lifespan, `LogOnlyEmailSender` (D10).
3. **Web**: pages `ForgotPassword`, `ResetPassword`, `ConfirmEmail` (+ a "check your inbox" page), the banner and
   resend button; `AccountLinks`; `ShopOptions.PublicBaseUrl` with start-up validation; link on the login page.
4. **Bicep / docs**: `Shop__PublicBaseUrl` app setting; README (local link in the log), `architecture.md` (outbox
   section, Identity), `OVERVIEW.md` roadmap 14.

## Tests
- **Application**: processor builds account e-mails at send time; user gone → skipped; per-account throttle (D6);
  checkout refuses an unconfirmed customer and saves nothing; composer texts; validators.
- **Integration** (through the pages, capturing sender):
  - register → confirmation e-mail → link → confirmed → checkout works; before that, checkout shows the message;
  - forgot password → e-mail → reset → old password fails, new works, another signed-in session ends;
  - unknown address, admin and blocked customer get the same page and **no** e-mail; a blocked customer stays blocked
    after a reset;
  - a used, changed or expired token (fake clock) is refused; the reset link of user A cannot reset user B;
  - the outbox row contains no token and no address; no captured log or span contains the token (D9);
  - the per-account throttle; the rate limit on the new POSTs.
- **Architecture**: unchanged rules hold (new services `internal`, controllers thin).

## Costs
None new. Azure Communication Services is already deployed; an e-mail costs about $0.00025.

## Out of scope
Admin password recovery and 2FA (D11), "e-mail taken" on registration (D5), changing the e-mail address, a "your
password was changed" notice, HTML e-mails, an admin page for failed messages.

## Done when
A customer can confirm the address and reset a forgotten password end to end (locally with the link from the log, in
Azure with a real e-mail); no token in the database, logs or traces; each commit 0 warnings, all tests green,
integration tests twice; this Status and the docs updated. No push: the owner pushes and opens the PR.

## Status
- 2026-11-13: plan written, waiting for approval. Open decisions: **D1, D2, D3, D10** (recommendation: (a) each).
- 2026-11-13: **approved** with the recommendations: D1 (a), D2 (a), D3 (a), D10 (a); the rest as proposed.
- 2026-11-13: **Parts A–D done in code** on `feature/password-reset-email-confirmation`, **not committed** (the owner
  commits; it can be split into the four commits of the table). No migration. Build 0 warnings (`--no-incremental`);
  26 architecture + 108 domain + 204 application tests, 149 integration tests **twice** – green.
  - Application: `AccountEmailMessage` / `AccountEmailKind`, `AccountEmailComposer`, `IAccountEmailContent`,
    `IAccountLinks`; `OutboxProcessor` composes asynchronously, outcome `skipped`; checkout refuses
    `OrderErrors.EmailNotConfirmed`; four new `IAccountService` methods; three validators.
  - Infrastructure: `AccountService` (register queues the confirmation in its transaction; throttle D6),
    `AccountEmailContent`, `PasswordResetTokenProvider` (1 h) + default provider (3 days), `AccountRules.IsBlocked`,
    `LogOnlyEmailSender` (D10).
  - Web: pages `ForgotPassword`, `ResetPassword`, `ConfirmEmail`; `ResendConfirmation`; notice on the checkout page;
    link on the login page; `AccountLinks`; `Shop:PublicBaseUrl`. Bicep: `Shop__PublicBaseUrl` (`az bicep build` OK).
  - Tests: Application `AccountEmailOutboxTests` (fresh token per send, retry = new token, skipped, payload without
    token or address), checkout refusal, validators. Integration `AccountEmailTests` (12): both flows end to end, wrong
    / used / foreign token, same answer and no e-mail for unknown, admin and blocked, block kills a waiting link,
    throttle, rate limit, resend, lifespans, no token in outbox, logs or spans.
  - **D9 measured:** the ASP.NET Core instrumentation records `url.query=?userId=Redacted&token=Redacted`; the test
    asserts exactly that, so it fails if the redaction is ever switched off.

- 2026-11-13: the owner checked it locally: **works**.

### Differences from the plan
| What | Why |
|---|---|
| `Shop:PublicBaseUrl` is required in **every** environment (Development: `appsettings.Development.json`, tests: the factory) | One rule, checked at start-up; no environment where a link could be built from nothing. |
| No "check your inbox" page: "forgot password" redirects to the login page with the (same) status message | The status message already exists on every page; one view fewer. |
| The confirmation notice is on the **checkout** page only, not on the basket | That is where it matters; the basket stays as it was. |
| The confirm link opens a page with a button; only the POST confirms | Mail scanners and link previews open links; a GET must not change anything. |
| No test with an **expired** token (fake clock) | Identity's `DataProtectorTokenProvider` uses the system clock, not `TimeProvider` (only `SecurityStampValidator` has one). The lifespans are tested through the options instead. |
| "Another signed-in session ends after a reset" is not tested end to end | It needs the 5-minute stamp check. Tested instead: the reset changes the stamp (the same link fails the second time); the session check itself is Identity's (Phase 12). |
| `ICustomerDirectory.IsEmailConfirmedAsync` (used by checkout and the checkout page) | One method, one interface; the fake in the Application tests treats everyone as confirmed unless listed. |

### Owner
1. Review, then commit (one or four commits) and push the branch; open the PR. The PR build proves the pipeline.
2. Locally (Development): register, look for `[log-only e-mail, Development] "Confirm your e-mail address"` in the
   console, open the link; try "Forgot your password?" the same way.
3. After the deploy: one real reset e-mail in Azure (the link must start with the app's host name).
4. Note: customers registered before this phase are **unconfirmed** (D3) and confirm before their next order.
