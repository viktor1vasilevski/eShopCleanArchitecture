# 0020 – Pay by card: the provider's fields on a page of their own, charged only when the server allows it

**Status:** Accepted, Phase 51. Builds on [ADR 0019](0019-online-payment-behind-a-port.md).

## Context
A customer without a PayPal account could not pay online. PayPal can take a card on the shop's own page: its script puts the
number, date and CVV into frames of its own site, so the shop never sees them. That brings three problems. A foreign script runs
on our page, against a CSP that allows only our own files. The bank may say no, and the customer wants to try another card. And
in a trial with the sandbox, **PayPal took the money even after 3-D Secure (the bank asks the cardholder) had failed**.

## Decision
- **A page of its own**, `/Payments/Card/{order}`, after the order is saved. It holds the order number, the amount and the
  fields: no address, no assistant.
- **The CSP names one exact host, for this one response** (`HttpContext.AllowEmbeddedSite`): script, connections, frames. No
  `'unsafe-inline'`, no `*.paypal.com`.
- **Only the server charges, and only when 3-D Secure allows it.** The rows of PayPal's table that say "continue" are in
  `PayPalAuthentication.AllowsCharge`; everything else is a no, also what PayPal adds one day. The rule is in `PayPalGateway`,
  so the page, the background work and the webhook all obey it. What the browser says is not even sent.
- **3-D Secure is asked for every card** (`SCA_ALWAYS`).
- **A new purchase only after a declined card.** PayPal closes that purchase, so two can never both be paid. After a failed
  confirmation the same purchase takes the next card.
- **At most five declined cards per order**, and the rate limit of orders: thieves try stolen cards in small shops.
- **An order keeps its way of paying** (`PaymentChannel`): started by card, it is finished by card.
- **Nothing about the card is stored or read**, not even the last four digits.

## Consequences
- On the card page the provider's script can do whatever the customer can. The small page limits what it can *read* there, not
  what it could *ask* the shop for. We trust PayPal with the money, so we trust it here. A checksum (SRI) is not possible: PayPal
  changes the file whenever it wants.
- The shop depends on how PayPal reports its results. A purchase with a declined card looks as if it still waits, with its old, good
  3-D Secure result, so the money is read first.
- Asking for 3-D Secure every time costs customers in a real shop; it would choose `SCA_WHEN_REQUIRED`.
- The number of declined cards is kept and shown to the admin.
- Another provider needs a script of its own: `card-payment.js` speaks PayPal's SDK.

## Alternatives
- **The fields in checkout** – the foreign script would run next to the address.
- **Our own form for the number** – the card data would pass through the shop, with all the rules for that (PCI DSS).
- **Pay by card on PayPal's page** – almost no code, but PayPal decides who is offered a card there.
- **PayPal's SDK v5** – more documentation, but PayPal calls it legacy.
- **Believe the browser's "succeeded"** – anybody can send it.

## Links
[`architecture.md` → Pay by card](../architecture.md#pay-by-card-phase-51), [Phase 51 plan](../prompts/51-card-payments.md) with what
the sandbox showed, [ADR 0019](0019-online-payment-behind-a-port.md).
