# Phase 16 – Two-factor sign-in for the admin

Read [`docs/OVERVIEW.md`](../OVERVIEW.md) first. Planned together with the audit trail (Phase 15) and split off at the
owner's request: the audit trail first, then this.

## Goal
The admin signs in with **password + a code from an authenticator app**; a stolen password alone no longer opens the
admin area.

## Learning focus
TOTP (RFC 6238) with ASP.NET Core Identity: enrolment, the extra sign-in step, recovery codes, lockout.

## Today's state (2026-11-13)
- `AccountService.LoginAsync` ignores `SignInResult.RequiresTwoFactor`; nobody has 2FA. `AddDefaultTokenProviders()`
  already registers the authenticator provider.
- `/mcp` authenticates with an API key as the configured admin (`IAdminLookup`), independent of the admin's sign-in.

## Decisions
| # | Question | Proposal | Why |
|---|---|---|---|
| C1 | For whom | **Admin only, required.** An admin without 2FA is sent to the enrolment page after the password and cannot open any other admin page until it is done. Customers: not in this phase. | The admin can change prices, cancel orders and block customers; a customer account is worth far less. "Optional" for the admin would mean "off". |
| C2 | Method | TOTP authenticator app (Microsoft/Google Authenticator, 1Password …) through Identity's `AuthenticatorTokenProvider`. No SMS, no e-mail codes. | Free, offline, standard (RFC 6238). SMS costs money and can be hijacked; an e-mail code is as strong as the mailbox the password reset already uses. |
| C3 | QR code | **(a) recommended:** generated **on the server** as an SVG image (package `QRCoder`, MIT, audited by NuGet Audit like every package) and shown as `<img src="data:…">`, plus the key as text. **(b)** key as text only. | The CSP allows `img-src data:` already, and no script is needed. (b) works but makes enrolment a typing exercise. |
| C4 | Recovery codes | 10 single-use codes, shown **once** after enrolment ("save them now"); a page to make new ones (the old ones stop working). | Losing the phone must not lock the owner out of their own shop for good. |
| C5 | Remember this device | **No.** Every admin sign-in asks for a code. *(Reversed on 2026-11-14 at the owner's request: [Phase 17](17-admin-2fa-remember-device.md).)* | One admin, few sign-ins; a 30-day cookie would make the second factor rare. |
| C6 | Wrong codes | Count towards the existing lockout (5 attempts, 15 minutes); the code page is under the `auth` rate limit. | A 6-digit code is guessable without a limit. |
| C7 | Turning it off | Not possible for the admin (required). "Reset authenticator" = enrol again (new key, new recovery codes). | Required means required. |
| C8 | MCP | Unchanged: the API key is its own credential (`/mcp` only). The admin it acts for (`Mcp:AdminUserEmail`) must have 2FA enabled, or `/mcp` answers 401. | Otherwise the key would be a way around "the admin needs 2FA". |
| C9 | Lost phone **and** codes | Out of scope; documented recovery: the owner resets the admin's 2FA directly in the database (step-by-step in `azure-setup.md`). | One admin, the owner has the database; a self-service flow would be another way in. |
| C10 | Audit | 2FA enrolled / reset / recovery codes renewed become security events of the audit trail (Phase 15). | Security changes are exactly what the trail is for. |

## Build
1. **Infrastructure**: 2FA in `AccountService` (enrol, verify, recovery codes, sign-in step), `AdminLookup` checks 2FA
   (C8), security events.
2. **Web**: admin pages Two-factor (enrol with QR, recovery codes), login step "Enter your code" (+ "use a recovery
   code"); a filter that sends an admin without 2FA to enrolment.
3. **Docs**: `architecture.md`, `azure-setup.md` (first sign-in in Azure = enrolment; C9 recovery), README.

## Tests
Integration: an admin without 2FA is forced to enrol; enrol with a TOTP computed in the test from the key; sign-in
needs the code; a wrong code counts towards lockout; a recovery code works once; `/mcp` refuses an admin without 2FA;
customers are not asked for a code; the security events are written.

## Costs
None. `QRCoder` is a free package.

## Out of scope
2FA for customers, passkeys/WebAuthn, self-service admin recovery (C9), "remember this device" (C5).

## Status
- 2026-11-13: plan written (split off from Phase 15), waiting for approval. Open decision: **C3** (recommendation (a)).
- 2026-11-13: **approved** with the recommendations (C3 (a): QR code on the server).
- 2026-11-13: **done in code** on `feature/admin-2fa`, **not committed**. No migration (Identity's columns and
  `AspNetUserTokens` exist). Build 0 warnings (`--no-incremental`); 26 architecture + 108 domain + 212 application
  tests, 170 integration tests **twice** – green.
  - Application: `LoginResponse.RequiresTwoFactor`, `TwoFactorSignInRequest`, `EnableTwoFactorRequest`,
    `TwoFactorSetupResponse`, validators + `TwoFactorCodeRules`, `AuthenticationMethods` (`amr`), three errors, audit
    actions `TwoFactorEnabled` / `TwoFactorReset` / `RecoveryCodesRenewed`, five `IAccountService` methods.
  - Infrastructure: `AccountService` (sign-in step, set-up, enable, renew, reset, events), `TwoFactorKeys`,
    `AdminLookup` (C8), `SecurityStampValidatorOptions.OnRefreshingPrincipal`.
  - Web: `AdminControllerBase` sends a session without `mfa` to `Admin/TwoFactor` (`[AllowWithoutSecondFactor]`);
    `TwoFactorController` + views Setup / Manage / RecoveryCodes; `LoginWithCode` / `LoginWithRecoveryCode`;
    `QrCodeImage` (`QRCoder` 1.8.1, `Directory.Packages.props`, lock files); menu item; Activity texts.
  - Tests: integration `AdminTwoFactorTests` (9) + one in `McpTests`; the seeded test admin has 2FA (key in the
    factory, `Totp` computes the code); `LoginWithCodeAsync`, `CreateAdminAsync`; admin tests updated to both steps.
    Application `TwoFactorRequestValidatorTests`.
  - **Found and fixed, each proven by a test that fails without the fix:**
    1. The security stamp check (every 5 minutes) builds the principal anew and **drops `amr`**: the admin would have
       been sent to the set-up page five minutes after every sign-in. `OnRefreshingPrincipal` carries it over.
    2. Identity stores recovery codes **with a dash** and compares exactly; normalising them like app codes (removing
       dashes) would have made every recovery code fail. They lose spaces only.

### Differences from the plan
| What | Why |
|---|---|
| "Signed in with a second factor" is read from the session's `amr` claim, not from the database per request | Identity writes it at sign-in; a database question on every admin request is not needed. Turning 2FA on (or resetting it) writes a new security stamp, so other sessions end anyway. |
| The set-up page signs a password-only session out if 2FA is already on (turned on elsewhere) | That session never proved the second factor; it must sign in again. |
| Wrong **recovery** codes count towards the lockout too | Identity does not count them ("random codes"); C6 says wrong codes count – all of them. |
| `QRCoder` brings `System.Drawing.Common` 6.0.0 transitively | Not used (`PngByteQRCode` writes the PNG itself); NuGet Audit reports nothing. Noted in case Audit ever does. |
| The two change-password pages said "signed out within 30 minutes" | Wrong since Phase 12 (5 minutes); corrected on the way. |
| **Not checked with a real phone** | The QR code and codes are proven with a TOTP computed in the test; scanning with an app is the owner's check. |

### Owner
1. Locally: log in as the admin → set-up page → scan the QR code with your phone → enter the code → save the recovery
   codes. Try a sign-in with a recovery code once.
2. Commit and push (the `feature/` prefix starts a build); open the PR.
3. After the deploy: the first admin sign-in in Azure is the set-up – have the phone ready. Until then `/mcp` answers
   401. If you ever lose phone and codes: `azure-setup.md`, "Two-factor sign-in".
