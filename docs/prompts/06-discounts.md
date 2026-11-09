# Phase 6 â€“ Discounts

Read [`docs/OVERVIEW.md`](../OVERVIEW.md) and [`docs/architecture.md`](../architecture.md) first. Phases 1â€“5 are done.

## Goal
The admin creates discounts for a product or a whole category, valid in a date range. The shop shows the discounted
price everywhere a price is shown: catalog, product page, basket, checkout and orders. An order freezes the discount
it got. Same features and rules as eShopAzure's discounts phase.

## Learning focus
- A **pricing rule in the domain**: `Discount.AmountOff(price)` and `PriceCalculator` ("best one wins").
- **Time as a dependency** (`TimeProvider`): "is this discount active now?" is testable by moving the clock.
- Plain monolith: `Discount.Product` / `Discount.Category` are real navigations; checkout prices the basket and places
  the order **in the same transaction** â€“ no price lookup through a module contract.

## Costs
None (local only).

## Decisions (approved 2026-11-09)
| # | Question | Proposal | Why |
|---|---|---|---|
| 1 | Rules | Same as eShopAzure: types `Percentage = 1` (whole 1â€“90) and `FixedAmount = 2` (per unit); scope `Product = 1` or `Category = 2`; `StartsAtUtc` required, `EndsAtUtc` optional (start inclusive, end exclusive); status computed (`Scheduled`, `Active`, `Expired`, `Disabled`); **best one wins**, no stacking, tie â†’ product discount; a fixed amount â‰¥ the price is not applied; amounts rounded to cents. | Proven rules; the comparison stays about architecture, not features. |
| 2 | Entity | `Discount` with `ProductId`/`Product` **or** `CategoryId`/`Category` (real FKs, cascade; check constraints for "exactly one target" and "end after start"); `RowVersion` + `IDiscountRepository` for the edit form (same pattern as products). | Real navigations: the admin list shows the target's name through the navigation, not a sub-query. |
| 3 | Where pricing happens | `IProductPricing` loads the discounts active now for a page of products (**one query**) and asks `PriceCalculator`. Used by the catalog, product page, basket and checkout. | Every shown and charged price comes from one place. |
| 4 | Order lines | `OrderLine` gets `ListUnitPrice` (before the discount) and `DiscountName` (nullable); `UnitPrice` is what was paid. `Order` computes `Subtotal` and `DiscountTotal`. `Order.Place` receives the price quote per line. Existing lines get `ListUnitPrice = UnitPrice` in the migration. | Past orders never change; the customer sees what they saved. |
| 5 | Local time | The admin types dates in the shop's time zone (`Shop:TimeZone`, default `Europe/Skopje`); stored as UTC. Customers see "until 15 Dec". | UTC everywhere in storage; people think in local time. |

## Build
1. **Domain**: `Entities/Discount`, enums `DiscountType`, `DiscountScope`, `DiscountStatus`, `ValueObjects/DiscountName`,
   `Services/PriceCalculator` + `PriceQuote`; `OrderLine` (`ListUnitPrice`, `DiscountName`), `Order.Subtotal/DiscountTotal`.
2. **Application**: `IDiscountAdminService` (list with status filter, get, create, update, enable/disable, delete),
   `IDiscountRepository`, `IProductPricing`; catalog and basket responses carry a `PriceQuote`; checkout passes quotes
   to `Order.Place`; validators, `DiscountErrors`.
3. **Infrastructure**: `DiscountConfiguration`, `DiscountRepository`, migration **`AddDiscounts`** (incl. back-fill).
4. **Web â€“ Admin**: *Discounts* menu (list, create/edit with product or category picker and local dates, on/off, delete);
   order details show list price, discount and paid price.
5. **Web â€“ Shop**: ~~old price~~ **new price** with a badge ("âˆ’20%") and "until â€¦" on cards and the product page;
   basket and checkout show the savings; my orders show subtotal / discount / total.
6. **Tests**: domain (percentage, fixed amount, rounding, fixed â‰¥ price, best-wins, tie, active window, statuses,
   order totals); application (validators, pricing with a fake clock, checkout freezes the discount); integration
   (admin creates a discount â†’ catalog shows it; category discount applies to a new product; checkout freezes it â€“
   changing or deleting the discount later does not change the order; expired / disabled ignored; non-admin denied).

## Out of scope
Coupons, order-level discounts, stacking, shop-wide discounts, per-customer discounts.

## Done when
Discounts can be managed; customers see and pay discounted prices only while active; orders keep their discount;
0 warnings; all tests pass (integration twice); the pipeline is green.

## Status
- 2026-11-09: plan written and **approved** together with Phase 7.
- 2026-11-09: code done. Build 0 warnings; Domain 95, Application 75, integration 73 tests green (integration twice).
  Migration `AddDiscounts` (table `Discounts`; `OrderLines.ListUnitPrice` back-filled with `UnitPrice`, `OrderLines.DiscountName`).
- 2026-11-09: pushed as `7d02205`; pipeline run #273 green. **Phase done.**

### Differences from the plan
| What | Why |
|---|---|
| `Discount.Create/Update` take the `Product` **or** `Category` entity (the scope follows from which one is given) | Same style as the other entities: navigation and key set together; the service loads the target (which also checks it exists). |
| `Order.Place` refuses a price quote whose list price differs from the product's current price | The admin may change a price between pricing and saving; the order must never freeze a stale price. |
| No discount list on the product's edit page (eShopAzure had one) | Not needed for the comparison; the Discounts page lists everything. |
| **Incident while building**: `dotnet ef migrations remove --no-build` used the old Web build and removed the uncommitted `AddBasketsAndOrders` instead of the new empty migration. It was regenerated with the Phase 6 parts excluded, so the two migrations stay separate. | Lesson: never use `--no-build` with `migrations remove`. |
