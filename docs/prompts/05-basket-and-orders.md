# Phase 5 â€“ Basket and orders

Read [`docs/OVERVIEW.md`](../OVERVIEW.md) and [`docs/architecture.md`](../architecture.md) first. Phases 1â€“4 are done:
admin, catalog, images, customers and reviews.

## Goal
A signed-in customer puts products in a basket, checks out with a delivery address and pays on delivery. The customer
sees their orders and can cancel one that has not been shipped. The admin sees all orders, moves them through their
statuses, and gets a **Customers** page (who they are, their orders and reviews, block / unblock).
Same features as eShopAzure's orders phase.

## Learning focus â€“ the heart of the comparison
- **Checkout in one transaction**: decrease stock, place the order, empty the basket â†’ one `SaveChanges`. eShopAzure
  needed "reserve stock â†’ save order â†’ give stock back on failure" across two modules.
- **Optimistic concurrency instead of a reservation**: two customers buying the last unit â€“ `Product.RowVersion`
  (already there) lets only one save win; the other gets a friendly message. No conditional SQL `UPDATE` needed.
- **Entities that own their children**: `Basket` â†’ `BasketItem`, `Order` â†’ `OrderLine` (no aggregates, but the parent
  adds/removes its own lines). Loading them **with** their children is the first real use of `Include` â†’ the specific
  repositories `IBasketRepository` and `IOrderRepository`.
- **Real navigations**: `OrderLine.Product`, `BasketItem.Product`, `Order.Customer`, `Basket.Customer`.
- Snapshots where the business needs them: an order line keeps the product name and the price paid.

## Costs
None (local only).

## Decisions (approved 2026-11-09)
| # | Question | Proposal | Why |
|---|---|---|---|
| 1 | Who has a basket, where | Signed-in customers only; one `Basket` per `Customer` in the database (`Basket.Customer`, FK cascade, unique). | Survives logout and other devices; anonymous baskets can come later. |
| 2 | Basket lines | `Basket` owns `BasketItem` (`Product` navigation, `Quantity` 1â€“99, max 20 lines). No prices stored â€“ the basket always shows the current price. | The order freezes the price; the basket never shows an outdated one. |
| 3 | Checkout | `IBasketRepository.GetForCheckoutAsync` loads the basket **with items and their products** (tracked). Then `product.DecreaseStock(qty)` for each line, `Order.Place(...)`, `basket.Clear()` and **one** `SaveChanges`. | One transaction: all or nothing, no compensation. |
| 4 | Two customers, last unit | `Product.RowVersion` makes the second save fail â†’ `ConcurrencyConflict` â†’ "Stock changed, please check your basket". The domain already refuses stock below 0. | The database guarantees no overselling; nothing new to build. |
| 5 | Order lines | `Order` owns `OrderLine` (`Product` navigation + FK **and** a snapshot of `ProductName` and `UnitPrice`). The total is computed by the order, never taken from a request. | The FK keeps integrity; the snapshot keeps what the customer bought and paid. |
| 6 | Statuses | `Placed = 1 â†’ Shipped = 2 â†’ Delivered = 3`; `Cancelled = 4` from `Placed` only (customer or admin). Cancel gives the stock back in the **same** transaction (lines loaded with their products). `RowVersion` on `Order`, so a cancel and a ship at the same time cannot both succeed. | Same rules as eShopAzure, without compensation. |
| 7 | Order number | Readable number from a SQL **sequence** (`2026-001000`), read through `IOrderRepository.NextNumberAsync`. | People talk about "order 2026-001042", not a GUID. |
| 8 | Payment and address | Pay on delivery only; delivery address (name, street, city, postal code, country, phone) entered at checkout, stored on the order as a value object. | No card data; personal data only for the customer and the admin. |
| 9 | Hidden product in the basket | Shown as "no longer available"; blocks checkout until removed. | â€“ |
| 10 | Account deletion (changes Phase 4) | Refused while an order is `Placed` or `Shipped`. Otherwise **one transaction**: orders are anonymised (address replaced; `Order.CustomerId` set to `NULL` by the FK `ON DELETE SET NULL`), the basket goes by cascade, then the user, customer and reviews as before. | Orders are the shop's bookkeeping; customers own their personal data. |
| 11 | Admin customers page | One query over `Customers` + `AspNetUsers` with counts of orders and reviews (navigations), in Infrastructure (it needs Identity's e-mail and lockout). Block / unblock = Identity lockout. | Same database â€“ a JOIN, not a merge of three modules in memory. |
| 12 | Rate limit | `orders` policy on checkout (per customer). | Abuse protection, as eShopAzure. |

## Build
1. **Domain**: `Entities/Basket` + `BasketItem` (`AddItem`, `ChangeQuantity`, `RemoveItem`, `Clear`),
   `Entities/Order` + `OrderLine` (`Place`, `Ship`, `Deliver`, `Cancel`, `Anonymise`, `Total`), `Enums/OrderStatus`,
   value objects `Quantity` and `DeliveryAddress`; `Customer` gets read-only `Orders` (for counts).
2. **Application**: `IBasketService`, `ICheckoutService`, `IOrderService` (my orders, cancel), `IOrderAdminService`
   (list, details, ship / deliver / cancel, count placed), `ICustomerAdminService` (list, details, block / unblock);
   `IBasketRepository`, `IOrderRepository`, `ICustomerDirectory` (Infrastructure: Identity data); validators, `OrderErrors`.
3. **Infrastructure**: configurations (owned `Quantity`, `DeliveryAddress`; FKs; sequence; row versions), repositories
   with `Include`, customer directory, account deletion in one transaction, migration **`AddBasketsAndOrders`**.
4. **Web â€“ Customer**: "Add to basket" on the product page, basket badge in the header, basket page, checkout
   (address + summary), confirmation, **My orders** (list, details, cancel).
5. **Web â€“ Admin**: **Orders** (filter by status, details, Ship / Deliver / Cancel, badge with orders to ship),
   **Customers** (list with search, details with orders and reviews, Block / Unblock), dashboard tiles.
6. **Tests**
   - Domain: basket rules, order totals and transitions, `Quantity`, `DeliveryAddress`, anonymising.
   - Application: checkout with fakes (empty basket, hidden product, stock decreased, conflict â†’ friendly error).
   - Integration: basket â†’ checkout â†’ stock decreased and basket empty **in one commit**; two customers racing for the
     last unit â†’ exactly one order; cancel gives stock back; hidden product blocks checkout; a customer cannot see
     another customer's order; admin status flow; blocked customer cannot log in; account deletion refused with an
     open order and anonymises finished ones.

## Out of scope
Real payments, shipping costs, taxes, discounts (Phase 6), order e-mails (Phase 7), invoices, returns, anonymous baskets.

## Done when
- A customer can buy products (pay on delivery), see and cancel their orders.
- Stock goes down on checkout and back up on cancel, never below zero, even with two buyers at once.
- The admin can process orders and see / block customers with their orders and reviews.
- 0 warnings; all tests pass (integration twice); the pipeline is green.

## Status
- 2026-11-09: plan written and **approved** (all twelve decisions).
- 2026-11-09: code done. Build 0 warnings; Domain 78, Application 68, integration 68 tests green (integration twice).
  Migration `AddBasketsAndOrders` (tables `Baskets`, `BasketItems`, `Orders`, `OrderLines`, sequence `OrderNumbers`).
- 2026-11-09: pushed as `7d02205`; pipeline run #273 green. **Phase done.**

### Differences from the plan
| What | Why |
|---|---|
| `Order.Place` itself takes the stock (`product.DecreaseStock`) and `Order.Cancel` gives it back, through `OrderLine.Product` | The rule "placing an order takes stock" lives in the domain; the service only loads and saves. `Place` checks every line first, so a failure changes no product. |
| `Basket.AddItem(product, qty)` takes the `Product` entity and refuses a hidden one | Same style as `Review.Create`: the navigation is set together with the key. |
| Order number: a plain ADO.NET command (`SELECT NEXT VALUE FOR`) instead of EF's `SqlQuery` | EF wraps raw SQL in a sub-query, where SQL Server does not allow `NEXT VALUE FOR` (found by the integration tests). |
| `CustomerDirectory` filters the `Customers â‹ˆ AspNetUsers` join **before** projecting to the response | A `Where` on an already constructed DTO cannot be translated to SQL (found by the integration tests). |
| `OrderListRequest` has no customer filter | The customer details page uses the generic repository with its own filter. |
| No `ListUnitPrice` / discount fields on order lines yet | They come with discounts (Phase 6). |
