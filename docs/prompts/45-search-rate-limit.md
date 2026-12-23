# Phase 45 – A rate limit on the search

## Goal
Every search in the shop sends its text to the paid embedding model, and anybody can search without signing in. The cost
is capped (10,000 tokens a minute, about $0.30 a day at most), but the cap is **shared**: one script can use it up, and
then everybody searches by name only. After this phase one visitor can use only a small part of it.

## Learning focus
- **A cost ceiling is not fairness.** The ceiling protects the owner's money; a limit per visitor protects the other
  visitors.
- **One endpoint, two costs**: the same page with and without a search. The limit belongs to the expensive case only.

## What exists
- `RateLimitingExtensions`: five policies, each a one-minute window per IP or per customer. The search has none.
- The page is `HomeController.Index`; it searches only when the query has a `search` value.
- The assistant searches too, through its own tool; it has its own limits (6 messages a minute, 20 a day).
- A 429 already shows a friendly page: "Please wait a minute and try again."

## Decisions
| # | Decision | Why |
|---|---|---|
| L1 | A new policy `search` on `HomeController.Index`, per signed-in customer, otherwise per IP. | The same mechanism as reviews and orders. |
| L2 | Only a request with a search text counts. Without one there is no limit. | Browsing calls no model, and "Back to the shop" on the 429 page must always work. |
| L3 | **30 searches a minute**, `RateLimiting:SearchPermitLimit`. | More than a person types, and paging through results counts too. 30 texts of 200 characters are about 1,500 tokens in English: about 15% of the shared cap (other alphabets need more tokens). |
| L4 | Over the limit: the 429 page, not a silent search by name. | See below. |

### L4: refuse, or search by name?
Searching by name only would fit "fallback, never an error" of [ADR 0017](../adr/0017-search-by-meaning-in-the-database.md),
but that rule is about a model that is **down**: the visitor did nothing wrong. Here somebody asks too often. A silent
fallback would give worse results without saying why, would still let a script run a database query each time, and needs
a new port between Web and Application. The 429 page is one attribute and says what to do.

The price: people behind one shared IP (an office) who are not signed in share the 30.

## Build
1. Tests first (`CatalogPagesTests`), with a low limit in a second app instance, like the review limit:
   - one search too many answers 429, and browsing without a search still works afterwards;
   - an empty search does not count.
2. `RateLimitPolicies.Search`, `RateLimitingOptions.SearchPermitLimit`, the policy in `RateLimitingExtensions`, the
   attribute on `HomeController.Index`.
3. `EShopWebApplicationFactory`: a high limit for the other tests, which share one IP.
4. Docs: `configuration.md`, `architecture.md` (its list also misses the assistant's limit), ADR 0017, `OVERVIEW.md`.

No migration, no Azure resource, no Bicep change (the default is used), no cost.

## Not in this phase
- A limit for browsing without a search, or for the product pages.
- A limit shared by several app instances: the windows live in memory, and there is one instance.

## Status
- [x] Plan approved (2026-12-23)
- [x] Built (branch `feature/search-rate-limit`): both new tests failed before the change; 0 warnings, all five test projects
  pass, integration and browser tests twice
- [x] Merged (PR #20) and deployed (2026-12-23, run 20261223.6), smoke test passed
