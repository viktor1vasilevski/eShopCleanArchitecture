# 0019 – Online payment behind a port: order first, the provider asked, never the browser

**Status:** Accepted, Phase 47.

## Context
Customers could only pay on delivery. Online payment brings a second system that shares no transaction with the shop's
database: the shop can roll back, the provider cannot. Answers get lost, customers close the browser half-way, a cancel
crosses with a payment. The first provider is the PayPal sandbox (test money); a Macedonian processor (cPay) may follow,
with another interface.

## Decision
- **Order first, payment second.** Checkout takes the stock and saves the order as `AwaitingPayment` in one transaction;
  only then is the provider called. Paid, the order becomes `Placed`.
- **No provider call inside a database transaction**: a slow provider must not hold locks on products.
- **The provider's answer to our server is the proof**, never the customer coming back. The amount and the currency are
  compared with the order.
- **A failure means "we do not know"**, never "it did not happen". So every call may be repeated, and nothing is cancelled
  without an answer.
- **The status alone decides whether an order can be paid**, not the clock. An order that is not paid within an hour is
  cancelled by the background sweep (ADR 0008), after asking the provider once more.
- **The payment row is the to-do list of refunds** (`RefundPending`), written with the cancel. The outbox would be wrong:
  its messages are deleted with the customer's account, and a refund must survive that.
- **One port, `IPaymentGateway`** (start, get, capture, refund). Orders know "paid online"; one class knows PayPal.
- **The sandbox address is a constant.** No setting can charge real money.

## Consequences
- An unpaid order holds stock for an hour, or longer while nobody uses the shop (then nobody misses it).
- Money that arrives for a cancelled order is recorded and sent back.
- Without the provider's keys the shop offers payment on delivery only. Azure has no keys yet (Phase 48).
- A second provider needs a class, its settings and a registration – and a review of the port. cPay expects a form with
  hidden fields instead of a redirect to an address, and its public description names no refund and no question from server
  to server. Those are to be asked first; the port was not widened on a guess.
- One provider at a time. A payment remembers its provider, and another one never touches it.

## Alternatives
- **Payment first, order second** – the customer could pay for something sold a second earlier.
- **Trust the return address** – anybody can type it.
- **PayPal's SDK** – four HTTP calls do not need it, and it would hide what they do.
- **Webhooks now** – they need a public address; until then the sweep finds what the browser did not report.

## Links
[`architecture.md` → Online payment](../architecture.md#online-payment-phase-47),
[Phase 47 plan](../prompts/47-paypal-payment.md), [ADR 0007](0007-transactional-outbox-in-the-web-app.md),
[ADR 0008](0008-signal-driven-background-work.md).
