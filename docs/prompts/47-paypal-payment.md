# Phase 47 – Pay with PayPal (Sandbox)

## Goal
Ana buys an icon. At checkout she chooses **Cash on delivery**, as today, or **PayPal**. With PayPal she confirms at
PayPal, comes back, and the order is paid. If she gives up, she can pay later from the order page, or the order is
cancelled by itself after an hour and the icon is for sale again. If a paid order is cancelled, she gets her money back.

Only the PayPal **Sandbox**: test money, no real payment is possible. This phase works locally; in Azure the choice is
not offered until Phase 48 (webhook, Key Vault, Bicep).

## Learning focus
- **Two systems, no common transaction**: the database can roll back, PayPal cannot. So every step is saved before the
  next one starts, and may be repeated without harm.
- **What proves a payment**: the answer PayPal gives to *our server*, never the customer's browser coming back.
- **The answer that never comes**: a capture may have worked although we got a timeout. Ask before doing it again.
- **A port that survives a second provider**: orders know "paid online", only one class knows PayPal.

## What exists
- Checkout takes the stock, saves the order and empties the basket in one transaction (ADR 0013).
- `Order`: Placed → Shipped → Delivered, or Placed → Cancelled (stock given back). Payment is a sentence in views and
  e-mails, not data.
- **The shop has no currency**: prices are shown as "30.00".
- The CSP allows forms to lead only to our own pages. `AllowFormTarget` (Phase 24) widens that for one response.
- Sweep tasks run in the background only while the database is awake anyway (ADR 0008).
- A sandbox payment was tried by hand on 2026-12-23: 10 USD completed with a US seller. With a seller from North
  Macedonia PayPal stopped before the approval, twice.

## Decisions
| # | Decision | Why |
|---|---|---|
| Y1 | **The shop sells in US dollars.** Prices are shown as `$30.00` everywhere (shop, admin, e-mails, assistant). The numbers in the database do not change. No conversion. | Decided by the owner. The customer pays exactly what they see. PayPal does not support MKD. |
| Y2 | **Order first, payment second.** New status `AwaitingPayment`; the stock is taken as today. | The other way round, a customer could pay for something sold a second earlier. The price: an unpaid order holds stock for a while (Y6). |
| Y3 | `Order.PaymentMethod` is `OnDelivery` or `Online`. An `Online` order has one `Payment` (own table): provider, provider's order and capture ids, amount, currency, status. | Orders never mention PayPal. No payer name or e-mail is stored: we do not need them. |
| Y4 | PayPal is called **outside** a database transaction. | A slow PayPal must not hold row locks on products. |
| Y5 | The return page asks PayPal to **capture**, then compares amount and currency with the `Payment`. Only then does the order become `Placed` and the "we received your order" e-mail goes out. | The return address can be typed by anybody. |
| Y6 | Unpaid orders are cancelled after **1 hour** (`Payments:HoldTime`), by a sweep task. It asks PayPal first: an approved payment is captured, not cancelled. | PayPal gives 3 hours to capture an order; an hour is enough for a customer and short for the stock. The sweep needs somebody using the shop, so it can be later than an hour, but then nobody was waiting for the stock. |
| Y7 | Money that arrives for an order cancelled meanwhile is recorded and **refunded**. | Cancel and capture can always cross. One rule covers every order of events. |
| Y8 | Cancelling a paid order sets the payment to `RefundPending` in the same transaction. The refund is asked for right after the commit; the sweep repeats it until PayPal confirms. | The payment row is the to-do list. The outbox would be wrong here: its messages are deleted with the customer's account, and a refund must survive that. |
| Y9 | `IPaymentGateway` in Application: start, get, capture, refund. `PayPalGateway` in Infrastructure, over `HttpClient`, no SDK. | Four calls; an SDK would hide what this phase is about, and it is one more package. |
| Y10 | The Sandbox address is a **constant**, not a setting. Keys from User Secrets, section `PayPalUs` (`ClientId`, `ClientSecret`). Without them PayPal is not offered. | No configuration mistake can charge real money. The keys are already stored under this name. |
| Y11 | The checkout and order pages allow `https://www.sandbox.paypal.com` as a form target. | Otherwise Chrome blocks the redirect after "Place order" (the bug of Phase 24). |

## States
```
Order:    AwaitingPayment ──paid──► Placed ──► Shipped ──► Delivered
                 │                    │
                 └──── cancelled ─────┴──► Cancelled

Payment:  Started ──captured──► Completed ──order cancelled──► RefundPending ──► Refunded
             │                                                       └──► RefundFailed (PayPal refuses; admin sees it)
             └──never paid──► Expired
```
- An awaiting order cannot be shipped, is not in "To ship" and not in the sales chart. It counts towards the limit of
  3 waiting orders and blocks deleting the account, like a placed one.
- Customer and admin (page and MCP) can cancel an awaiting order.

## When something fails half-way
| What happens | Result |
|---|---|
| PayPal cannot be reached at checkout | The order exists; its page says so and offers **Pay now** |
| Ana cancels at PayPal | Back on the order page: **Pay now** or **Cancel order** |
| Ana approves and closes the browser | Nothing is charged yet; the sweep captures it |
| The app stops between the capture and the save | The payment is still `Started`; the sweep asks PayPal, sees it is captured, and confirms the order |
| The return page is opened twice, or together with the sweep | One capture (same `PayPal-Request-Id`; PayPal allows one capture per order) and one e-mail |
| The hour ends while Ana is at PayPal | Only the status decides, not the clock: while the order still waits, the return page takes the money. Once the sweep cancelled it, nothing is captured and the page says so |
| PayPal answers "pending" | The order keeps waiting and does not expire; the sweep asks again |
| Amount or currency differ | The order is not confirmed; an Error in the log, which the alert of Phase 43 sends |
| PayPal is down when the hour ends | Nothing is cancelled without an answer; the admin still can |

## Build
Each step ends with a build with 0 warnings and the fast tests. Tests come first.

1. **Dollars** – one place that formats money, used by all views, e-mails and the assistant; MCP descriptions say USD.
2. **Domain** – `PaymentMethod`, `Payment`, `AwaitingPayment`, `Order.ConfirmPayment`; cancel from both states.
3. **Database** – one migration that only adds: `Orders.PaymentMethod` (existing orders: on delivery) and `Payments`
   with a row version.
4. **Application** – `IPaymentGateway`, `IPaymentService` (start, confirm, expire, refund), checkout with a payment
   method, e-mail texts ("already paid", "your money is on its way back", "cancelled because it was not paid"),
   `PaymentErrors`, a metric.
5. **Infrastructure** – `PayPalGateway` (token kept in memory until it expires, 15 s timeout), `PaymentSweepTask`,
   options, the payment's status in the audit trail (its amount never changes). No key, token or approval link in a log.
6. **Web** – the choice at checkout, **Pay now**, the return and cancel pages, payment details for customer and admin,
   the new status in filters, badge and chart.
7. **Docs** – ADR 0019 (payments behind a port), `architecture.md`, `configuration.md`, `testing.md`, `mcp-server.md`,
   a study-guide tour, `OVERVIEW.md`, `README.md`.

### Tests
- **Domain**: every allowed and refused transition; cancelling gives the stock back once.
- **Application**: with a fake gateway, every row of the table above.
- **Integration**: `PayPalGateway` against a fake PayPal (`HttpMessageHandler`, as `FakeImageHost` does); a lost commit
  after the capture; return page and sweep at the same time; somebody else's payment is "not found"; a pending refund
  survives deleting the account; the keys do not appear in the log.
- **Browser**: checkout → a fake payment page on **another origin** → back to a paid order. This is the only test that
  sees the CSP rule (Y11).
- **By hand, with the owner**: one payment and one refund in the real Sandbox, against throw-away containers. The owner
  signs in as the sandbox buyer.

No Azure resource and no cost. After the merge Azure shows dollars and gets the new table, but offers no PayPal.

## cPay later
Same shape: the customer leaves for the provider's page and comes back. What its public specification shows, and what
would have to change:

| cPay | What it means |
|---|---|
| Starts with a form POST of hidden fields, not a link | The gateway's start result needs form fields next to the address |
| Amount in MKD × 100 | Convert USD to MKD at a fixed rate, in the cPay class; `Payment` already stores the charged amount and currency |
| No signature, no server-to-server check, no refund described | **Must be asked at CaSys.** With only a browser redirect, a payment could be faked (Y5) |

Orders, checkout and the sweep stay as they are. Nothing of this is built now.

## Not in this phase
- The webhook and PayPal in Azure: Phase 48. Before it, check what an older version of the app does with
  `AwaitingPayment` orders after a rollback: it would show them as "Placed".
- Real payments, partial refunds, paying a cash order online afterwards, changing the payment method of an order.

## To check while building
- ~~How long PayPal remembers a `PayPal-Request-Id`~~ 6 hours for orders (its published API specification); for refunds it
  does not say. So the state is asked first: a refund looks whether the money is already back.
- PayPal answers "not found" for an order it forgot, and the shop reads that as "not paid". Not found in the
  documentation: whether it can also forget a *paid* one. It would matter only if the answer to a capture was lost and
  nobody used the shop for a long time after. The webhook (Phase 48) closes this.
- ~~Whether PayPal's page leads on to another origin, which the CSP would block~~ No: the payment in the real sandbox
  went through in a browser.

## Status
- [x] Direction approved (2026-12-23): order first, two phases, US dollars without conversion
- [x] Plan approved (2026-12-23); built step by step, the owner looks at each step before the next one
- [x] Built (branch `feature/paypal-payment`)
  - [x] Step 1, dollars
  - [x] Step 2, the rules (`Order`, `Payment`); not stored yet. The new status also needed a colour and a badge: the
    dashboard has a colour per status and failed without one
  - [x] Step 3, the database (`AddPayments`): only adds. Tried on a throw-away database of the version before, with an
    order in it: old orders, and orders the old app writes during a deployment, are paid on delivery
  - [x] Step 4, the flow, against a fake bank (no page uses it yet). Changed on the way: the return page does not look at
    the clock, or Ana could read "nothing was charged" just before the sweep takes the money. New: an e-mail for money
    that arrives after a cancel, because the cancel e-mail said "nothing will be charged"
  - [x] Step 5, the connection to PayPal and the background work, against a fake PayPal that speaks the messages of the
    published specification. The real sandbox is tried by hand after step 6, when there is a page to start from
  - [x] Step 6, the pages. **Pay now** first asks whether the customer already approved, so an approved or still checked
    payment is not asked for twice. The bank of the browser test is on another *site*, not only another port: so the test
    also sees whether the customer is still signed in after coming back (`SameSite`)
  - [x] Tried in the real sandbox (2026-12-23), on throw-away containers: the owner paid $10.00 and cancelled, and PayPal
    returned the money; coming back without paying charged nothing; the background work cancelled an order that was not
    paid in time and gave its stock back. No approval link or token in the log. Not tried there: a declined, pending or
    refused payment (only against the fakes)
  - [x] Step 7, docs, new pictures for the README, and three small corrections: EF Core no longer warns at every start about
    the default of `Orders.PaymentMethod`; the Privacy page says what the shop really keeps (it said "no personal data");
    the sales chart says that unpaid online orders are left out
- [x] Merged and deployed (PR #25, 2026-12-23). Azure offers payment on delivery only, until Phase 48
- [x] Afterwards (branch `feature/paypal-button`): a *Pay with PayPal* button with PayPal's logo instead of the radio buttons, and
  "We accept PayPal" in the footer. No Visa or Mastercard logos: whether PayPal takes a card without an account is not confirmed
