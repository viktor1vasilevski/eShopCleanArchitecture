# Troubleshooting

Known problems and their fixes, collected from the phases. Each entry: what you see → why → what to do.

## Local
- **No admin can log in after `dotnet run`** → `Seed:Admin:Email` or `Seed:Admin:Password` is missing (a warning in the
  log), or an admin already existed when you changed them (seeding never changes an existing admin). → Set both User
  Secrets (README, Local setup); to start over, drop the local database
  (`dotnet ef database drop -p src/eShopMonolith.Infrastructure -s src/eShopMonolith.Web`) and run again.
- **Images fail, `/health/ready` is `Unhealthy`** → Azurite is not running. → Start it (README, Product images).
- **Azurite: *"The API version … is not supported"*** → the emulator is older than the Azure SDK. → Start it with
  `--skipApiVersionCheck`, or update it.
- **The confirmation or reset link is nowhere** → locally there is no mail server. → In Development the log-only
  sender writes the whole e-mail to the console: `[log-only e-mail, Development] "Reset your password"`.
- **Integration tests fail at once with a Docker error** → Docker Desktop is not running. → Start it; the first run
  pulls the SQL Server and Azurite images (~40 s and more).
- **Restore fails in the pipeline with a lock file error** → `Directory.Packages.props` changed without refreshing the
  lock files; a pull request of Dependabot always starts like this. → `.\scripts\refresh-packages.ps1` on that branch and
  commit the changed `packages.lock.json` files ([`ways-of-working.md`](ways-of-working.md#package-updates)).
- **A view's script or style does nothing** → the Content Security Policy blocks inline code (and an architecture test
  fails). → Move it to `wwwroot/js` / `wwwroot/css`; a confirm dialog is `<form data-confirm="…">`.
- **The assistant is "not available right now", or the log shows 401 from Azure OpenAI** → Visual Studio asks for a token
  from the wrong tenant: set `AZURE_TENANT_ID` ([`configuration.md`](configuration.md), below the settings table).
- **"PayPal isn't available at this time" after the buyer signs in** → the sandbox seller's country: with one from North
  Macedonia every payment stopped there, with a US one it works. → Create a US Business account and an app for it (README,
  Online payment).
- **"The card fields could not be loaded"** → PayPal's script did not come (an ad blocker, no network) or PayPal does not offer cards
  to this seller. → Try without the blocker; then *Apps & Credentials* → the app → *Expanded Credit and Debit Card Payments*. A
  CSP error in the browser's console means PayPal uses a new host: see [ADR 0020](adr/0020-card-fields-of-the-provider.md).
- **Checkout does not offer PayPal** → the keys are missing. → README, Online payment. The log shows an Error if PayPal
  refuses them.

## Admin sign-in and two-factor
- **Every admin page sends me to *Set up two-factor sign-in*** → the admin area requires the second factor; this is the
  first sign-in. → Scan the QR code, enter the code, keep the 10 recovery codes.
- **Lost the phone and every recovery code** → there is no self-service way back, on purpose. → Reset the second factor
  in the database (`azure-setup.md`, "Two-factor sign-in"); locally the same SQL against the local database.
- **Locked out** → 5 wrong passwords or codes lock the account for 15 minutes; a password reset never lifts a lockout.
  → Wait 15 minutes.

## Claude and MCP
- **claude.ai says *"couldn't be confirmed"*** → the sign-in was finished in a different browser from the one where
  Claude started it (`state` check). → Start again and do everything in one browser.
- **"Allow" on the consent page does nothing (Chrome)** → fixed in Phase 24 (`form-action` for the registered app's
  origin). If it comes back, check the page's `Content-Security-Policy` header.
- **The connector worked and now gets 401** → the connection was revoked: a password change or reset, *"Forget
  remembered devices"*, an authenticator reset, or *Revoke* in *Connected apps*. → Connect again.
- **`/mcp` answers 404** → `Mcp:Enabled` is `false` (or missing) where the app runs.
- More: [`mcp-server.md`](mcp-server.md).

## Azure
- **An e-mail "eShopMonolith (dev): the shop failed"** → in the last 24 hours a customer got an error, or the shop gave
  up on something. → Follow the link to the results in the e-mail: `What` is the response and page, or the part of the
  shop. The details: Application Insights → *Failures*, or *Logs* with `AppExceptions | order by TimeGenerated desc`.
- **The first request (or tool call) after a quiet period is slow or times out** → the F1 app sleeps and the
  serverless database pauses after 60 idle minutes; resuming takes up to a minute. → Try again; the second call works.
- **"We'll be back on 1 …" (503) on every page that reads the database, late in the month** → the free monthly amount of the database is used
  up and it is paused until the 1st (`AutoPause`, no charges). Check *Free monthly vCore seconds* on the database's
  Overview in the portal. → Wait for the next month. Wake-ups you do not need (an open SSMS connection, an MCP
  connector that Claude keeps calling) use the amount faster.
- **The app does not start after the PayPal keys were set** → only some of the three are there; the log says *Set both
  PayPalUs:ClientId and PayPalUs:ClientSecret, or neither*. → Set the missing one, or disable all three, and restart
  (`azure-setup.md`, "PayPal").
- **Checkout in Azure does not offer PayPal, or `/webhooks/paypal` answers 404** → the keys or the webhook id are missing or
  disabled, or the app was not restarted after they were set.
- **Paid at PayPal, but the order waits** → no message arrived. The sweep settles it after an hour, while somebody uses the shop. PayPal's
  developer site lists every message it sent and the shop's answer. **400**: the log says *PayPal does not confirm a message*
  → `PayPalUs--WebhookId` is not the id of this webhook. **503**: see the next entry. No message: the webhook has another address
  or not the two kinds of event.
- **The e-mail "the shop failed" names `503 POST /webhooks/paypal`** → PayPal or the waking database did not answer in time.
  No customer saw it, and PayPal sends the message again. → Nothing to do, unless it comes every day: then look for the
  warning *A message about a payment was not handled* in the log.
- **Order e-mails arrive late** → the app was asleep; the outbox sends when it wakes. Nothing is lost. Check the spam
  folder: the sender is `DoNotReply@<guid>.azurecomm.net`.
- **`/health/ready` answers 404** → it needs the current deployment's key in `X-Health-Key` (`azure-setup.md`, "Check
  it").
- **A Bicep what-if or deployment by hand fails to compile the parameter file** → `HEALTH_READY_KEY` or
  `ALERT_EMAIL` is not set in the environment (`azure-setup.md`, "Preview a change before pushing").
- **Testing the action group says "There was a problem completing this test"** (activity log: *There are no valid
  receivers in the request*) → the address is not confirmed yet. → Enter the code Azure sent to it (`azure-setup.md`,
  bootstrap step 11), then test again.
- **The deployment fails with *The secret pipeline variable alertEmail is not set*** → create it (`azure-setup.md`,
  bootstrap step 11) and run the pipeline again.
- **The deployment fails with *AuthorizationFailed* on a role assignment** → Bicep assigns a role that the condition on
  the pipeline's *Role Based Access Control Administrator* assignment does not list. → Widen the condition
  (`azure-setup.md`, bootstrap step 4b).
- **Key Vault: the secret is "in a deleted but recoverable state"** → *Manage deleted secrets* → *Recover*, then add a
  new version.
- **The admin does not exist after the first deployment** → seeding runs in the background work's first sweep, i.e.
  after the first request that uses the database. → Set the Key Vault secrets, restart, open the shop's home page,
  wait a few seconds.
- **A value changed in the portal is back to the old one** → the next deployment wrote Bicep's value. → Change
  `infra/main.bicep`.
