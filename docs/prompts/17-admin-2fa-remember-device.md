# Phase 17 – "Remember this device" for the admin's two-factor sign-in

Read [`docs/OVERVIEW.md`](../OVERVIEW.md) and [`16-admin-2fa.md`](16-admin-2fa.md) first. This phase **reverses decision
C5 of Phase 16** ("no remember this device") at the owner's request (2026-11-14). C7 stays: two-factor sign-in cannot be
turned off for the admin.

## Goal
The admin enters the code from the phone **once per browser**: with "Don't ask for a code on this device" ticked, the
next sign-ins from that browser need the password only, for 30 days. Every other browser still asks for the code.

## Learning focus
Identity's second cookie (`Identity.TwoFactorRememberMe`): what it holds, how the security stamp ends it, and why a
sign-in that skips the code step comes back as `amr = pwd`.

## Today's state (2026-11-14)
- `AccountService.SignInWithTwoFactorAsync` passes `rememberClient: false` (C5).
- `AdminControllerBase` lets a session in only with the claim `amr = mfa`. A password-only session is sent to
  `Admin/TwoFactor`, which signs it out when 2FA is already on.
- Identity skips the code step for a remembered browser, but signs that session in with `amr = pwd`. Switching
  `rememberClient` on alone would therefore end in a loop: password → admin page → set-up page → signed out.

## Decisions
| # | Question | Proposal | Why |
|---|---|---|---|
| D1 | Where is the switch | A checkbox on the **code page** (`LoginWithCode`), unticked by default: "Don't ask for a code on this device for 30 days". Not offered on the recovery-code page. | The choice belongs to the browser that just proved the code. Unticked by default: a shared or borrowed computer stays safe unless the admin decides otherwise. Identity has no "remember" for recovery codes, and a recovery code is the emergency path. |
| D2 | How long | **30 days**, fixed from the day the code was entered (constant next to the other account lifetimes). | Long enough to stop being a nuisance, short enough that a forgotten laptop stops being trusted on its own. Identity's default would be 14 days. |
| D3 | What a remembered sign-in may do | Everything in the admin area, like a sign-in with a code. The session is marked with its own value (`amr = pwd` + a `remembered device` marker claim), and the admin filter accepts `mfa` **or** that marker. | The browser proved the second factor earlier; asking again for parts of the admin area would bring the code back through the side door. A separate marker (not a faked `mfa`) keeps the audit trail and the code honest about how the session signed in. |
| D4 | Taking it back | Button **"Forget remembered devices"** on `Admin/TwoFactor` (Manage): a new security stamp – every remembered browser and every other session ends; this session stays signed in. Changing the password and "Reset authenticator" already write a new stamp, so they forget all devices too. | A lost or sold laptop must be cut off without having the laptop. Identity cannot list devices (the memory is a cookie, not a row), so it is all or nothing. |
| D5 | Cookie | Same rules as the sign-in cookie: `HttpOnly`, `SameSite=Lax`, `Secure` outside Development, set in `AddShopCookies`. | It is a credential: whoever holds it needs only the password. |
| D6 | MCP | Unchanged (C8): 2FA stays on for the account, so `/mcp` keeps working. | Nothing is turned off. |
| D7 | Audit | Two new security events: `TwoFactorDeviceRemembered`, `TwoFactorDevicesForgotten`. | "Which sign-ins skipped the code, and since when" is exactly what the trail is for. |
| D8 | Customers | Not affected – they have no 2FA. | Out of scope since Phase 16. |

## Build
1. **Application**: `TwoFactorSignInRequest.RememberDevice`; `AuthenticationMethods.RememberedDevice`; audit actions
   (D7); `IAccountService.ForgetRememberedDevicesAsync`.
2. **Infrastructure**: `AccountService` – pass `rememberClient`, mark a password sign-in that skipped the code step
   (D3), forget devices (D4), events; remember-cookie lifetime (D2).
3. **Web**: checkbox on `LoginWithCode` (+ view model); `AdminControllerBase` accepts the marker (D3); button + text on
   `TwoFactor/Manage`; cookie options (D5); Activity texts for the two events.
4. **Docs**: `architecture.md` (two-factor section), README (admin sign-in), `16-admin-2fa.md` (note at C5),
   `OVERVIEW.md` (phase list).

## Tests
Integration: ticked → the next password sign-in from the same client opens the admin area without a code; unticked →
the code is asked again; a second client (no cookie) is asked for the code; the remembered session can open admin pages
and is not sent to the set-up page (also after the 5-minute security stamp refresh); "Forget remembered devices" → the
next sign-in asks for the code and this session stays signed in; a password change forgets the device; the cookie's
flags; the two security events. Application: validator/request tests where the request changed.

**To prove, not assume:** Identity checks the remember cookie's security stamp only when the cookie is older than the
validation interval (5 minutes). If "forget" right after "remember" still skips the code, the forget action must also
be enforced another way – the test above decides.

## Costs
None. No new package, no migration (a cookie, plus two enum values in the audit trail).

## Out of scope
Turning 2FA off for the admin (C7 stays), a list of remembered devices, remembering after a recovery code, a setting
for the number of days, 2FA for customers.

## Status
- 2026-11-14: plan written, waiting for approval.
- 2026-11-14: the owner answered "1" to the four proposals; taken as **approved as written** (30 days, unticked by
  default, a remembered device may do everything, forget = all or nothing). Say so if that was not meant.
- 2026-11-14: **done in code** on `main`'s working tree, **not committed**. No migration, no new package. Build
  0 warnings (`--no-incremental`); 26 architecture + 108 domain + 212 application tests green.
  **Integration tests written but NOT run** – Docker Desktop was not running. `AdminRememberDeviceTests` (8) is new;
  the whole integration project must still pass twice before this phase counts as done.
  - Application: `TwoFactorSignInRequest.RememberDevice`, `AuthenticationMethods.RememberedDevice`, audit actions
    `TwoFactorDeviceRemembered` / `TwoFactorDevicesForgotten`, `IAccountService.ForgetRememberedDevicesAsync`.
  - Infrastructure: `AccountService` (remember, mark the remembered sign-in, forget, events), `ShopSignInManager`.
  - Web: checkbox on `LoginWithCode`, `AdminControllerBase` accepts the mark, `TwoFactor/ForgetDevices` + card on
    Manage, remember-cookie options in `AddShopCookies`, Activity texts.
  - Docs: `architecture.md`, README, `OVERVIEW.md`, note at C5 in `16-admin-2fa.md`.

### Differences from the plan
| What | Why |
|---|---|
| The mark is **one** `amr` value (`pwd+remembered-device`), not `pwd` plus a second claim | Identity's `RefreshSignInAsync` (password change, set-up page) keeps only the first `amr` claim; a second one would be lost and the admin sent to the set-up page. |
| `ShopSignInManager` compares the remember cookie's security stamp on every password sign-in | The "to prove" point above, answered from Identity's source: the cookie's stamp is checked only once it is older than 5 minutes. `Forgetting_the_devices_brings_the_code_back_everywhere_at_once` is the test for it – **not yet seen failing without the fix** (no Docker). |
| Lifetime and flags of the remember cookie both live in `AddShopCookies` (Web), not next to `AccountTokens` | One place for everything about that cookie; the Manage page reads the number of days from there. |
| No new Application test | The request got one flag without a validation rule; the behaviour is covered by the integration tests. |

### Owner
1. Start Docker Desktop and run the integration tests twice (`dotnet test tests/eShopMonolith.IntegrationTests`) – or
   ask Claude to, once Docker runs.
2. Locally: log in as the admin, tick the box on the code page, log out, log in again (no code asked). Then
   *Two-factor sign-in → Forget remembered devices*, log out, log in (code asked again).
3. Commit on a `feature/` branch and open the PR – a push to `main` deploys.
