# Phase 51 – Pay by card (Sandbox)

## Goal
Ana has no PayPal account. At checkout she chooses **Pay by card**. The order is saved, and the next page of our shop asks for
the card. She types it, her bank may ask her to confirm, and the order is paid. If the bank says no, she reads that on the same
page and tries another card.

Only the PayPal **Sandbox**: test cards, no real payment is possible.

## Learning focus
- **A form that is not ours inside a page that is**: the number, date and CVV are fields in PayPal's frames. The card number
  never reaches our server, our script or our log.
- **A foreign script on our page**: what the CSP must allow, and how to allow it on one page only.
- **3-D Secure**: the bank confirms the cardholder. The *server* reads the result before it takes the money.
- **A payment that needs more than one try**, without taking the money twice.

## What was found
In PayPal's documentation (read on 2026-12-27):
- **A US seller may take Visa and Mastercard in USD**
  ([eligibility](https://developer.paypal.com/docs/checkout/advanced/eligibility/)). In the sandbox the account "should
  automatically have this capability"; the switch is *Apps & Credentials → the app → Features → Accept payments → Expanded Credit
  and Debit Card Payments* ([get started](https://developer.paypal.com/studio/checkout/advanced/getstarted)). Live needs a request.
- **PayPal calls the JavaScript SDK v6 current and v5 legacy**
  ([PayPal's AI toolkit](https://github.com/paypal/ai-toolkit/blob/main/skills/paypal-best-practices/references/js-sdk-v6.md)).
  v6 has card fields with 3-D Secure ([guide](https://developer.paypal.com/expanded/card-fields.md)).
- **3-D Secure for a US seller is contradictory**: "supported only in countries with a PSD2 compliance mandate"
  ([card fields](https://developer.paypal.com/v5/expanded/3d-secure/integrate/card-fields)), but the
  [test page](https://developer.paypal.com/docs/checkout/advanced/customize/3d-secure/test/) lists test cards for the United States.
- **Which results may be charged** is a [table of PayPal](https://developer.paypal.com/docs/checkout/advanced/customize/3d-secure/response-parameters/).
- A bank's "no" can be tried: the name `CCREJECT-REFUSED` on the card
  ([card testing](https://developer.paypal.com/tools/sandbox/card-testing/)).

In our code:
- **A payment can be started only once.** `Payment.RecordStart` refuses a second purchase, on purpose: the shop would forget
  the first one, which the customer may be paying. PayPal's sample of a declined card shows the *purchase* as finished
  (`COMPLETED`, its capture `DECLINED`), so another card probably needs a new purchase.
- `ApprovalUrl` is required by `RecordStart`; a card payment has none.
- The background work and the webhook take the money of every approved purchase. They must obey the 3-D Secure rule too.
- The CSP allows only our own scripts, connections and frames.

## Approaches
| | What Ana sees | For | Against |
|---|---|---|---|
| **A. PayPal's card fields on our page, SDK v6** (recommended) | Stays in the shop | Teaches the four points above; PayPal's current SDK | A foreign script on one page; more unknowns, so step 0 |
| B. The same with SDK v5 | Stays in the shop | More documentation, also for 3-D Secure | Legacy: a new integration would start old |
| C. PayPal's own page with "pay by card" | Leaves the shop, as today | Almost no code | PayPal decides who is offered a card there; almost nothing new to learn |

## Decisions
| # | Decision | Why |
|---|---|---|
| C1 | Approach **A**. | See above. |
| C2 | **Order first, then a page of its own** `/Payments/Card/{id}` with only the order number, the amount and the card fields. | The rule of Phase 47 stays. The foreign script never runs on a page with the address, and the CSP is widened for this page only. |
| C3 | The CSP names **exact sandbox hosts**, measured in step 0 (one host). No `'unsafe-inline'` for scripts. | PayPal suggests `*.paypal.com`. If its *styles* need more than a nonce, the owner decides before it is built. |
| C4 | The money is taken only by our server, and only when PayPal's 3-D Secure table says "continue". The rule is in `PayPalGateway`, so the page, the background work and the webhook all obey it. | The answer the browser gets can be forged. |
| C5 | 3-D Secure is asked for **every** card payment (`SCA_ALWAYS`). | Otherwise a US seller would probably never see it. A real shop would choose `SCA_WHEN_REQUIRED`: fewer customers give up. |
| C6 | A new purchase replaces the old one **only when PayPal says the old one is finished without money**. It gets its own `PayPal-Request-Id` (payment id + number of the try). | So two purchases can never both be paid. No table of tries is needed. |
| C7 | At most **5 declined cards per order**, besides the rate limit of orders. A failed 3-D Secure is not counted: it uses up no purchase, and the server never asks the bank for the money. | Thieves try stolen cards in small shops ("card testing"). |
| C8 | Who started with PayPal finishes with PayPal, and the same for a card. | Two open purchases for one order is what C6 forbids. Changed only if step 0 shows that one purchase can be paid both ways. |
| C9 | Nothing about the card is stored, also not the last four digits. The order says "Paid by card (PayPal)". | We do not need it. |

## When something goes wrong
| What happens | Result |
|---|---|
| The bank declines the card | Same page: "Your bank declined the card. Nothing was charged." Another card can be tried |
| The bank does not confirm Ana (3-D Secure) | The same, and the server never asks for the money |
| Ana closes the bank's window | Nothing is charged; she can try again |
| She closes the browser after confirming | The background work takes the money, as for PayPal |
| The answer to the capture is lost | PayPal is asked first, as today |
| Two tabs try a card at the same moment | One purchase wins (`rowversion`); the other tab reads the new state |
| PayPal's script does not load | The page says so and links to the order |
| The hour ends | The order is cancelled, as today |

## Build
Each step ends with a build with 0 warnings and the fast tests. Tests come first.

0. **A throw-away trial, outside the repository**, against the real sandbox. Its answers are below.
1. **Domain** – how a payment is made (PayPal's page or card), a start without a link, a new try (C6, C7).
2. **Database** – one migration that only adds: how the payment is made and the number of the try. Check what the version before
   does with such a payment after a rollback.
3. **Application** – start by card, "declined" as an answer of its own, the texts, a metric of declined payments.
4. **Infrastructure** – the card purchase in `PayPalGateway`, the 3-D Secure table, nothing else about the card is read.
5. **Web** – the button at checkout and on the order page, the card page, its script in `wwwroot`, the CSP for one response.
6. **Docs** – a new ADR (a foreign script on one page), `architecture.md`, `testing.md`, the study guide, the Privacy page,
   `OVERVIEW.md`, `README.md`.

### Tests
- **Domain / Application**: every row of the table above, with a fake gateway.
- **Integration**: every row of PayPal's 3-D Secure table; a declined card, then a good one, is one payment; two tabs at once; the
  widened CSP is on the card page and nowhere else.
- **Browser**: the card page with a fake SDK served from **another site**: paid, declined and then paid. Only a browser sees a
  mistake in the CSP.
- **By hand, with the owner**: a paid, a declined and a not confirmed test card in the real sandbox, and one refund.

No new Azure resource, no cost, no new key: the client id is public by design. Azure has PayPal switched on, so cards are offered
there right after the merge.

## What step 0 showed (2026-12-27)
A small page outside the repository, our US sandbox seller, PayPal's test cards, SDK v6, a browser driven by Playwright (Chromium).

1. **Cards are offered** to our seller (`advanced_cards`), with nothing to switch on.
2. **The CSP needs one host**, `https://www.sandbox.paypal.com`, in `script-src`, `connect-src` and `frame-src`. No nonce, no
   `'unsafe-inline'`, also while the bank asks. The bank's window is a frame inside PayPal's, so our
   `Cross-Origin-Opener-Policy: same-origin` and `payment=()` can stay. Tried enforced, not only reported.
3. **3-D Secure works** for the US seller, with and without a question from the bank. The result is in
   `payment_source.card.authentication_result`.
4. **PayPal does not enforce it.** After a *failed* confirmation the capture still took the money. C4 is the only protection.
5. **The state of the purchase does not say that it was confirmed.** With 3-D Secure it stays `CREATED`, as if nobody had typed a
   card; without it, it becomes `APPROVED`. The shop has to read the result of 3-D Secure.
6. **After a failed confirmation or a closed window** the same purchase takes another card.
7. **After a "no" from the bank** the purchase is dead (`ORDER_ALREADY_CAPTURED` for the next card), but reads as `CREATED` with
   the old, good 3-D Secure result and a `DECLINED` capture. So the captures are read **first**: otherwise the background work
   would ask for the money of a declined card again and again. This is the only case for a new purchase (C6).

Not tried: Firefox and Safari, a phone, whether one purchase can be paid both ways (so C8 stays).

## Not in this phase
Real payments, saved cards, Apple Pay and Google Pay, cPay, separate PayPal keys for Azure.

## Status
- [x] Approved by the owner (2026-12-27): a card page of its own with SDK v6, 3-D Secure for every card payment, at most 5 tries
- [x] Step 0, the trial: cards and 3-D Secure work for our seller
- [x] Step 1, the rules: `PaymentChannel` (page or card), `Payment.RecordDecline`, `DeclinedCards`. No page uses it yet
- [x] Step 2, the database (`AddCardPayments`): two columns with defaults. Tried on a throw-away database of the version before, with a
  payment in it: old payments, and payments the old app writes during a deployment, are made on the provider's page.
  After a rollback (read in the code, not tried): the old app sees a card purchase as not paid, so it takes no money for it; "Pay now"
  shows an error, or after a declined card leads to PayPal's page; the order expires after an hour
- [x] Step 3, the logic, against the fake bank: `StartCardAsync`, "declined" as an answer of its own (page, background work, webhook), the
  way to pay in `CheckoutRequest`, the metric `declined`. Nothing calls it yet
- [x] Step 4, the connection to PayPal: the card purchase and the 3-D Secure table in `PayPalGateway`. Tried with the shop's own class in
  the real sandbox (2026-12-27): confirmed with and without a question, a bank without 3-D Secure, not confirmed, no result, nothing typed,
  declined; asked twice, the money is taken once; a refund of a card payment works
- [x] Step 5, the page: `/Payments/Card/{id}`, the buttons at checkout and on the order, the CSP for that one response. Tried in the whole
  shop on throw-away containers with the real sandbox (2026-12-27, Chromium): paid with and without a question, declined and then paid on
  the same page, not confirmed, the bank's window closed, mistyped and empty fields, a refund. Learned: no postal code is needed; the
  SDK checks the fields only when they are sent and throws, with the field's name in the text
- [x] Step 6, the docs: ADR 0020, architecture, testing, study guide, README, the Privacy page
- [x] All five test projects (2026-12-27): 684 fast tests, 522 integration and 16 browser tests, the last two twice
- [x] Merged (PR #37) and deployed (2026-12-27, run 455). In Azure the owner paid by card and the refund worked; the second payment
  stopped before PayPal was asked, because the free database was used up ([Phase 52](52-database-pause-page.md))
- [ ] By hand: the cards that need or fail 3-D Secure, Firefox, a phone
