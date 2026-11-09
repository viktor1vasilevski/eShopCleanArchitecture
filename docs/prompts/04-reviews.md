# Phase 4 – Customers and reviews

Read [`docs/OVERVIEW.md`](../OVERVIEW.md) and [`docs/architecture.md`](../architecture.md) first. Phases 1–3 are done:
admin login, catalog, product images.

## Goal
Visitors can register as customers. A customer can rate a product (1–5 stars) and write a review, edit and delete it,
and delete their account. Reviews are public only after the admin approves them. The shop shows the average rating
on product cards and the approved reviews on the product page. Same features as eShopAzure's reviews phase.

## Learning focus
- **Real navigations across "areas"**: `Review.Product`, `Review.Customer` with foreign keys – what eShopAzure had to
  replace with ids, contracts (`ICatalogProductLookup`) and copied names.
- **One transaction for a use case that touches several tables**: registration (Identity user + customer) and account
  deletion (user, customer, reviews) are each one commit – eShopAzure needed ordered steps across modules.
- Ratings computed **in the catalog query itself** (a projection over `Product.Reviews`), not in a second query and
  a dictionary join.
- A small state machine in the domain (review status), enums without a meaningful `0`.
- Identity for customers: registration, roles, rate limiting.

## Costs
None (local only).

## The key question: how does a review point to its author?
`AppUser` (Identity) lives in **Infrastructure** – it derives from `IdentityUser`, and Domain has no package
references. So a domain entity cannot have a navigation to `AppUser`.

| Option | How | Verdict |
|---|---|---|
| **A. Domain `Customer` entity** (proposed) | New entity `Customer` (`Id` Guid, `UserId` → `AspNetUsers.Id` unique FK, `DisplayName`). `Review.Customer` → `Customer`. Later `Order.Customer` → `Customer` too. `AppUser` keeps only sign-in data. | Domain stays clean; real navigations everywhere; the display name lives in **one** place (no copy on every review, no "rename everywhere"); the admin is simply not a customer. |
| B. FK only, no navigation | `Review.CustomerId` (string) with an EF-only FK to `AspNetUsers`; author name copied onto the review (as eShopAzure). | Database integrity, but no navigation and the name copy/sync stays – little difference to the modular version. |
| C. Move `AppUser` into Domain | Domain references `Microsoft.Extensions.Identity.Stores`. | Breaks "Domain has no dependencies". |

## Decisions (approved 2026-11-09)
| # | Question | Proposal | Why |
|---|---|---|---|
| 1 | Author of a review | **Option A**: domain entity `Customer`; `AppUser.DisplayName` moves to `Customer.DisplayName` (value object, 2–50 chars). The header still shows it (claim filled from `Customer`). | See above. |
| 2 | Registration | Creates `AppUser` (role `Customer`) **and** `Customer` in **one transaction** (`AccountService`, Infrastructure). Never an admin. No e-mail confirmation yet. | Never a user without a customer row, or the other way round. |
| 3 | Review links | `Review.Product` (FK, `Restrict` – products are never deleted) and `Review.Customer` (FK, **cascade**). `Product.Reviews` read-only, only for queries (like `Category.Products`). One review per customer and product (unique index). | The database guarantees the links. |
| 4 | Moderation | `ReviewStatus`: `Pending = 1`, `Approved = 2`, `Rejected = 3`. New and edited reviews are `Pending`; only `Approved` ones are public and counted. Reject with an optional reason shown to the author. | Nothing a stranger writes reaches the shop unreviewed. |
| 5 | Concurrency in moderation | `RowVersion` on `Review`; a specific `IReviewRepository : IRepository<Review>` (token on the moderation list, `TrySetConcurrencyToken`) – the same pattern as `IProductRepository`. | The admin approves exactly what they read; an edit in between is a conflict. |
| 6 | Ratings in the shop | Average and count of approved reviews **inside** the catalog projection (`p.Reviews.Where(r => r.Status == Approved).Average(...)`), no stored totals. | One query per page; always correct. |
| 7 | Hidden products | No new reviews; existing ones stay and show again when the product is shown. | Same idea as `IsActive`. |
| 8 | Account deletion | Password required; deleting the `AppUser` deletes `Customer` and their reviews by **cascade** – one statement, one transaction. (Phase 5 will decide what happens to orders.) | Customers own their data; no ordered steps needed. |
| 9 | Abuse protection | Rate limits on register (with login, `auth`) and on posting reviews (`reviews`, per user). | Same as eShopAzure. |
| 10 | Public name | Only `DisplayName` is shown; the e-mail never. | Personal data. |

## Build
1. **Domain**: `Entities/Customer` (`Create(userId, displayName)`, `Rename`), `Entities/Review`
   (`Create(product, customer, rating, title, text)`, `Edit` → Pending, `Approve`, `Reject(reason)`; invalid transitions
   throw), `Enums/ReviewStatus`, value objects `Rating` (1–5) and `DisplayName`.
2. **Application**: `IReviewService` (customer: write, edit, delete own, my reviews, my review of a product),
   `IReviewModerationService` (admin: list by status, approve, reject, delete, pending count), `IReviewQueryService`
   (approved reviews of a product, rating of one product), `ICustomerService` (profile, rename);
   `IAccountService.RegisterAsync` / `DeleteCustomerAsync`; catalog responses get `RatingAverage` / `RatingCount`;
   validators, `ReviewErrors`, `AccountErrors`.
3. **Infrastructure**: configurations for `Customer` and `Review` (owned `Rating`/`DisplayName`, indexes, check
   constraint on the rating, FKs), `ReviewRepository`, `AppUser.DisplayName` removed, claims factory reads the
   customer, migration **`AddCustomersAndReviews`**.
4. **Web – Customer**: `/Account/Register`, `/Profile` (display name, change password, delete account),
   `/Profile/Reviews` (my reviews with status), product page (rating, approved reviews paged, write/edit/delete my
   review), stars on product cards, header links for customers.
5. **Web – Admin**: *Reviews* in the menu with a pending badge; list filtered by status (default *Pending*),
   approve / reject (reason) / delete; dashboard tile "Reviews waiting".
6. **Tests**
   - Domain: review status transitions, `Rating`, `DisplayName`, `Customer`.
   - Application: services with fakes (one review per product, hidden product, someone else's review = not found,
     moderation conflict).
   - Integration: register → `Customer` role + customer row (one transaction), cannot reach `/Admin`, admin cannot
     review; pending → approved → visible; average counts only approved; one review per product (unique index);
     customer cannot edit someone else's review; rename shows on all reviews; account deletion removes reviews
     (cascade); `reviews` rate limit returns 429.

## Out of scope
E-mail confirmation and password reset by e-mail, external logins, admin replies, "helpful" votes, review images,
the admin's customer list (Phase 5).

## Done when
- A visitor can register, log in, review a product, edit and delete the review, rename themselves and delete the
  account.
- The admin can approve, reject and delete reviews; only approved ones are public and counted.
- 0 warnings; all tests pass (integration twice); the pipeline is green.

## Status
- 2026-11-09: plan written and **approved** (option A, all ten decisions).
- 2026-11-09: code done. Build 0 warnings; Domain 63, Application 62, integration 60 tests green (integration twice).
  Migration `AddCustomersAndReviews` (tables `Customers`, `Reviews`; drops `AspNetUsers.DisplayName`, which was empty).
- 2026-11-09: checked locally by the owner; pushed; pipeline run #272 green. **Phase 4 is done.**

### Differences from the plan
| What | Why |
|---|---|
| `IRepository<T>.FindAsync(predicate)` added (tracked, first match) | Services load "the customer of this user" or "my review" by a condition that follows a navigation (`r.Customer.UserId == userId`). |
| `Review.Create` checks that the product is active (domain rule), using the `Product` navigation | The rule lives in the entity; the service only loads the product. |
| No `GetSummaryAsync` in `IReviewQueryService` | The rating is part of the catalog responses (one query), so the product page does not need it separately. |
| Profile e-mail + display name: one query joining `Customers` and `AspNetUsers` (`AccountService.GetProfileAsync`) | Same database, same context – a plain JOIN. |
| `IAccountService.RefreshSignInAsync` | After a rename the cookie claim (display name in the header) is re-issued. |
