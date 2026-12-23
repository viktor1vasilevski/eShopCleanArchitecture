# Phase 48 – PayPal in Azure, and PayPal tells the shop

## Goal
Ana pays in the shop on the internet, not only on the developer's computer. She approves the payment, her phone dies, and
she never comes back to the shop. Today the shop finds out when it asks, an hour later and only if somebody uses it. After
this phase PayPal sends the shop a message, and the order is paid seconds after Ana approved it.

Still only the PayPal **Sandbox**: test money, no real payment is possible.

## Learning focus
- **A webhook**: another system calls ours. The address is public, so anybody can call it: who is speaking?
- **A message is a hint, not a proof.** It says *which* payment to look at. What happened to it, the shop asks PayPal.
- **Messages get lost, repeated and mixed up.** The use case already bears that, because every step can be repeated.
- **Secrets in the cloud**: a person puts them in Key Vault, the app reads them with its managed identity, and neither the
  repository nor the pipeline ever sees them.

## What exists
- **Key Vault is already there**, with the first admin's e-mail and password. The app may read it, the developer may write
  it, and its values are read once, at start-up. So this phase needs **no new resource, role or Bicep setting**.
- `PaymentCollector` asks PayPal, takes the money of an approved payment and writes it down. It already bears the customer's
  return, a second tab, a cancel and the sweep at the same time.
- The sweep finishes what nobody reported: payments older than an hour, and open refunds. It stays, as the safety net.
- `/mcp` is a precedent for an address that a program calls: bare status codes, no cookie, 404 when it is not configured.
- Without the keys the shop offers payment on delivery only. That is Azure today.

## Decisions
| # | Decision | Why |
|---|---|---|
| Z1 | Three secrets in the existing Key Vault, set by the owner: `PayPalUs--ClientId`, `PayPalUs--ClientSecret`, `PayPalUs--WebhookId`. The same sandbox keys as locally. | The app already reads this vault; the names match the existing section. The webhook id is no secret, but it belongs to the other two. |
| Z2 | `POST /webhooks/paypal`: no sign-in, no anti-forgery token, a small size limit, a rate limit, bare status codes. Without a webhook id it is a 404. | PayPal has no account in the shop. Locally nothing changes: PayPal cannot call `localhost`. |
| Z3 | **Who is speaking: the shop asks PayPal** (`verify-webhook-signature`), before it touches the database. The message is passed on exactly as it came. | One more call through the client that exists. PayPal prefers checking the signature ourselves, with its certificate: no extra call, but downloading and trusting a certificate is code where a small mistake opens the door. |
| Z4 | **The message only names the payment.** Then `PaymentCollector` runs, as when the customer comes back. Amount and status in the message are not read. | One way to confirm an order, already tested. A wrong, old or repeated message changes nothing. |
| Z5 | Two kinds of message: `CHECKOUT.ORDER.APPROVED` (Ana approved, take the money) and `PAYMENT.CAPTURE.COMPLETED` (a payment that was being checked went through). | The others change nothing that is urgent. A declined payment and an open refund stay with the sweep. |
| Z6 | The answer: **200** when it is done or there is nothing to do, **400** when PayPal did not send it, **503** when PayPal or the database does not answer. | PayPal repeats everything but a 2xx, up to 25 times in 3 days. So the shop keeps no queue of its own, and a sleeping app or database is not a problem: the next attempt finds them awake. Every 503 is a warning in the log, so a message that keeps failing is seen before it has woken the database 25 times. |
| Z7 | A payment the shop does not know is a **200** and a line in the log, not an error. | Local and Azure share the keys, so Azure also hears of payments made on the developer's computer. Each such message can wake the paused database for an hour, of about 55 free ones a month: acceptable for a few trials. |
| Z8 | The message is never stored or logged. | It can contain the buyer's name and e-mail. |
| Z9 | Under the PayPal button: **"Test shop: use a PayPal sandbox account. No real money is charged."** | The shop is public. A visitor's real PayPal account does not work there, and nobody should type a real card into a test page. |

## When something goes wrong
| What happens | Result |
|---|---|
| Ana approves and comes back, and the message arrives at the same moment | One capture, one e-mail; the slower one sees that it is paid |
| The message arrives twice, or after the order was paid | 200, nothing changes |
| A stranger sends an invented message | 400; the database is not even asked |
| A real message arrives for a cancelled order | As today: nothing is taken; money taken before goes back |
| The app sleeps, the database is paused, PayPal does not confirm the message | 503 or no answer; PayPal tries again |
| All messages are lost | The sweep, as today |
| The webhook id is wrong | Every message is a 400, with a warning in the log; the sweep still works |

## Build
Tests come first. Each step ends with 0 warnings and the fast tests.

1. **Application** – the use case `IPaymentNotificationService.HandleAsync`: finds the payment and runs the collector. A small
   port, `IPaymentNotificationReader`, turns a raw message into "this payment", "nothing for us", "not genuine" or "do not
   know". Orders and checkout do not change, and cPay could implement it later.
2. **Infrastructure** – the PayPal class for it, `PayPalOptions.WebhookId` (refused at start-up without the two keys);
   `FakePayPal` learns to confirm a message.
3. **Web** – the endpoint with its limits, and the sentence of Z9.
4. **Pipeline** – the smoke test also sends `POST /webhooks/paypal` without a signature: 400 (on) or 404 (off).
5. **Docs** – ADR 0019 (webhooks were "not now"), `architecture.md`, `configuration.md`, `deployment.md`, `azure-setup.md`
   (set the keys, change them, switch PayPal off), `testing.md`, `troubleshooting.md`, a study-guide tour, `OVERVIEW.md`,
   `README.md`.

### Tests
- **Application**: every row of the table that the use case decides, against the fake gateway.
- **Integration**: message → paid order with one e-mail; twice, and together with the customer's return; an invented one
  leaves the database alone; unknown payment; PayPal silent → 503, then the repeated message succeeds; too large, too
  many, not configured; no name, e-mail or key in the log.
- **By hand, in Azure, with the owner**: see below. It is the only test with real messages from PayPal.

No migration. **No new Azure resource and no new monthly cost**; reading three more secrets costs far less than a cent.

## Switching it on
After the merge and its deployment Azure still offers payment on delivery only. Then the owner, once:
1. In the PayPal Developer site, in the sandbox app: add a webhook with the shop's address and the two kinds of message.
   PayPal shows its **Webhook ID**.
2. In PowerShell: three commands that put the values into Key Vault (typed at a prompt, so they are not in the console's
   history), and one that restarts the app. They will be in `azure-setup.md`. No new permission is needed.
3. Together: pay as the sandbox buyer and **close the browser right after approving**. The order must become *Placed* by
   itself. Then cancel it and see the refund. At the end, look at the log for personal data.

### Switching it off
Without the keys the shop no longer asks PayPal, so an open payment would stay open and hold its stock. So: first see in the
admin that no order awaits payment and no refund is open, then disable the secrets and restart. (Disabled, not deleted: the app skips them too, and they can be switched on again.)

## Not in this phase
- Real payments. The sandbox address stays a constant.
- **Own keys for Azure: wanted, but later** (decided by the owner on 2026-12-23). A second sandbox app at PayPal, under the same US
  seller, free and without code: a webhook of its own and three new values in Key Vault. Then a key lost in one place does not
  open the other, and a trial payment on the developer's computer no longer wakes the database in Azure. Until then both share
  the keys (Z1, Z7).
- A refund made by hand on PayPal's site: the shop does not notice it, as today.
- cPay.

## To check while building
- The daily e-mail "the shop failed" (Phase 43) counts every 503, so also one of this address, although no customer saw it. As
  with the assistant (A6 there): if it turns out to be noise, the query leaves it out. `troubleshooting.md` explains it.
- ~~Where the message about a capture carries PayPal's order id~~ `supplementary_data.related_ids.order_id`. If it is missing
  one day, the shop logs a warning and the sweep finishes the payment.
- How long PayPal waits for an answer. Its documentation does not say; a cold start plus a paused database can take a
  minute. Even if PayPal hangs up, its next attempt succeeds.
- Whether a message can be confirmed only once, or again when it is repeated.

## Status
- [x] Plan approved (2026-12-23), with the keys shared by both places for now
- [x] Built (branch `feature/paypal-azure`), step by step; the owner looks at each step before the next one
  - [x] Step 1, the use case. It runs against fakes; nothing calls it yet
  - [x] Step 2, the connection to PayPal, against a fake PayPal that checks every byte of a message. Two questions of this plan
    are answered by PayPal's published specification: a message about money carries the order id
    (`supplementary_data.related_ids.order_id`), and the check answers only `SUCCESS` or `FAILURE`. Still nothing calls it
  - [x] Step 3, the public address `POST /webhooks/paypal` and the sentence under the button. Tried with a fake PayPal, and its
    limits also on the real web server. A message over 64 KB is a 413, and more than 60 a minute from one address a 429
  - [x] Step 4, the smoke test. Its script was tried with pretended answers; the first real run is the deployment
  - [x] Step 5, the docs. The commands of `azure-setup.md` were run with a pretended Azure. All five test projects passed, the
    integration and browser tests twice; a click in `LayoutTests` that sometimes came before the menu was open now waits
- [x] Merged (PR #27) and deployed (run 431) on 2026-12-23; the smoke test got 404, because PayPal was still off
- [x] Switched on and tried in Azure on 2026-12-23, with real messages from the sandbox:
  - The customer never came back (signed out before approving): PayPal's message arrived 8 s after the approval, was confirmed by
    PayPal, and the order was *Placed* 3 s later. Without it: an hour.
  - The customer came back at the same moment as the message: one capture, both messages 200.
  - Cancelled: the money went back at once.
  - The log of the trial has no warning, no e-mail address, no payer data and no token.
- Still not known, because it did not happen: how long PayPal waits for an answer, and whether it confirms a repeated message.
