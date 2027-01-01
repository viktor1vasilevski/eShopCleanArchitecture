# Phase 52 – A page for the month's end: the free database is used up

## Goal
The database in Azure is free for 100,000 vCore seconds a month. When they are used up, Azure pauses it until the 1st of the next
month. It happened on 2026-12-27, in the middle of a payment by card. Visitors read "An unexpected error occurred … Please try
again": nothing says why, and trying again cannot help. After this phase they read what happened and when the shop is back.

## Learning focus
- **An error the shop can explain is not "something went wrong".** 503 with `Retry-After` says "come back then"; 500 says "broken".
- **An error page must not need what is broken.** Ours reads the database, too.

## What the visitor reads
The texts are in English, as everywhere in the shop. On 18 July:

> **We'll be back on 1 August**
>
> **The shop is taking a break.** It is a learning project that runs on free cloud resources, and this month's free database time is
> used up.
>
> Your account, your basket and your orders are safe. There is nothing you need to do: the shop opens again by itself on
> **1 August**, in **14 days**.
>
> *Thank you for your patience!*

On the last day of the month: "tomorrow". On the 1st: "We're opening again – please try again in a few minutes."
No error number, no trace id, no "Back to the shop": that button would lead to the same page.

## What exists
- Azure reports the pause as SQL error **42119** (read in our log of 2026-12-27) and answers fast, without a wait.
- `GlobalExceptionHandler` chooses the status and the log level; then `/Home/Error` runs through the whole pipeline again.
- That page uses the shop's layout, and for a signed-in customer its header counts the basket **in the database**. Every five minutes
  the sign-in cookie is checked there, too. So for a signed-in customer the error page itself should fail, and the browser get an
  empty 500. Read in the code, not seen yet: a test has to show it first.
- PayPal's webhook already answers 503, so PayPal sends its message again.
- The assistant's script shows a `message` from the answer; the card page's script shows a general text.

## Decisions
| # | Decision | Why |
|---|---|---|
| P1 | Only error 42119, also inside another exception. One small class in Infrastructure knows the number. | Every other error keeps its page. The text of the message may change, the number should not. |
| P2 | The date is **computed**: the 1st of the next month, UTC. | It is right in July, too. Reading it from Azure's text would break with the text. |
| P3 | On the 1st the page promises minutes, not another month. | The database may need a moment to come back. One vCore cannot use up 100,000 seconds in one day, so on the 1st it is never a new pause. |
| P4 | **503** and `Retry-After`, not stored by any cache. | Browsers, search engines and PayPal understand it. |
| P5 | The handler shows both error pages **itself**, in a plain layout: name, message, no menu. | No second trip through the sign-in, no basket: nothing that needs the database. |
| P6 | A script that asked (card page, assistant) gets the same reason as JSON. | A page inside JSON helps nobody. |
| P7 | Logged as a warning. The daily e-mail still comes, because it counts every answer of 500 or more. | The owner should know that the shop is closed; once a day is enough. |

## Build
Tests first; a fault in `DatabaseFaults` makes the database answer 42119.
1. **Recognise and compute**: the error, also wrapped; the date in July, in December (the next year), on the last day and on the 1st.
2. **The pages**: 503 and the text for a visitor, a signed-in customer and an admin; another error still gives 500, and its page now also
   works for a signed-in customer whose cookie is due for its check; JSON for the two scripts; one browser test of the card page.
3. **Docs**: `architecture.md`, `troubleshooting.md`, `OVERVIEW.md`. Phase 51's status gets its test results and what was seen in Azure:
   a card paid and refunded.

The owner sees a picture of the page, on a computer and a phone, before the hand-over.

No migration, no Azure resource, no cost, no setting.

## When it reaches Azure
A deployment needs the database (migrations, smoke test), so probably only after 1 January 2027. **Merge it then**: this pause will not
show the new page, the next one will.

## Not in this phase
- Using less of the free amount. Since 20 December the database used 5,000–10,000 seconds on most days; about 3,200 a day last a month. That
  deserves a phase of its own, soon: with the same use, January ends early, too.
- A warning before the amount is used up.
- A shop that works without its database (a stored copy of the catalog).

## Status
- [x] Plan approved (2026-12-27)
- [x] The tests first: 22 failed, among them the suspicion above – a signed-in customer got an empty 500. Then the code
- [x] All five test projects (2026-12-27): 684 fast tests, 541 integration and 19 browser tests, the last two twice
- [x] The owner saw the page in the browser and approved it (2026-12-27)
- [x] Merged (PR #39) and deployed (run 459) on 2027-01-01, when the database was back. The page itself was not seen in Azure: it
  shows only while the database is paused for the rest of a month
