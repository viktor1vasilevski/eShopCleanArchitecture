# Phase 2 – Catalog

Read [`docs/OVERVIEW.md`](../OVERVIEW.md) and [`docs/architecture.md`](../architecture.md) first. Phase 1 (admin login,
`AppDbContext`, generic repository, CI) is done.

## Goal
The admin manages **categories** and **products** in the Admin area. Anyone (no login) can browse the catalog:
list active products, search, filter by category and open a product's details. Same features as eShopAzure's
catalog phase – built the plain-monolith way.

## Learning focus
- The first **rich entities** on the `Entity` base: factories, intent-named methods, value objects.
- A real **navigation and foreign key** between entities (`Product.Category`) – what eShopAzure could not have
  across modules (here both are in the same area, but it sets the pattern for orders and reviews).
- The **generic repository** in practice: CRUD and projections without `Include` – and the first case that needs a
  **specific repository** (optimistic concurrency on `Product`).
- One `SaveChanges` per use case; SQL errors mapped to `CommonErrors` by `IUnitOfWork`.

## Decisions (approved 2026-11-09; decision 1 changed during the build, see Status)
| # | Question | Proposal | Why |
|---|---|---|---|
| 1 | How are value objects stored? | Single-value VOs (`CategoryName`, `ProductName`, `UnitPrice`, `StockQuantity`) are mapped with **value converters** → plain columns (`Name nvarchar(100)`, `Price decimal(18,2)`, `Stock int`). | A unique index on `Category.Name` just works (eShopAzure needed an *owned type* for it, which then confused the audit interceptor). Queries and projections stay simple (`c.Name.Value` → `c.Name` column). |
| 2 | Navigation between `Category` and `Product` | `Product.CategoryId` + `Product.Category` (FK, **`Restrict`** on delete). `Category.Products` as a **read-only** navigation, only for queries (counts). Products are changed only through `Product` (`MoveToCategory`). | Plain monolith: the database guarantees the link. `c => c.Products.Count()` works in a projection without `Include`. A product is not a "child" of a category, so `Category` has no methods that add products. |
| 3 | Delete a category | Only when empty: the service checks `IRepository<Product>.ExistsAsync(p => p.CategoryId == id)` → `CatalogErrors.CategoryHasProducts`. The `Restrict` FK is the safety net (a race → `CommonErrors.InUse`). | A friendly message in the normal case; the database stops the rare race. |
| 4 | Products are never deleted | `Activate` / `Deactivate`; inactive products are hidden from customers. | Later orders and reviews point at products (real FKs). |
| 5 | Optimistic concurrency | `RowVersion` (shadow property) on **`Product`** only. A specific **`IProductRepository : IRepository<Product>`** with `GetForEditAsync` (projection incl. the token) and `TrySetConcurrencyToken`. Categories: last write wins. | Setting the original row version needs EF Core, so it lives in Infrastructure (decision 1 in OVERVIEW: "special query → specific repository"). Same behaviour as eShopAzure. |
| 6 | Customer read side | A separate read-only `ICatalogService` that only ever returns **active** products; admin uses `ICategoryService` / `IProductService`. A hidden product is 404 for customers. | One place guarantees "hidden means hidden". |
| 7 | Admin change password | **Include** it in this phase (`/Admin/Account/ChangePassword`), as eShopAzure did in its catalog phase. | Small; the admin should not depend on the seed password. |

## Build
1. **Domain**
   - `Primitives/ValueObject` (equality by components).
   - `ValueObjects/`: `CategoryName` (max 100), `ProductName` (max 200), `UnitPrice` (> 0, ≤ 1,000,000, 2 decimals),
     `StockQuantity` (≥ 0, `Add`, `Subtract` – never below 0).
   - `Entities/Category`: `Create(name, description)`, `Rename`, `UpdateDescription` (max 1000).
   - `Entities/Product`: `Create(name, description, price, stock, category)`, `UpdateDetails`, `ChangePrice`,
     `SetStock`, `IncreaseStock`, `DecreaseStock`, `MoveToCategory`, `Activate`, `Deactivate`, `IsInStock`.
   - `Exceptions/DomainErrorCodes`.
2. **Application**
   - `Interfaces/`: `ICategoryService`, `IProductService`, `ICatalogService`, `IProductRepository`.
   - `Services/`: `CategoryService`, `ProductService`, `CatalogService` – generic `IRepository<Category>` /
     `IRepository<Product>` with projections; `IProductRepository` only for edit + concurrency.
   - `Helpers/DomainResult.Try` (`DomainException` → failed `Result`); `Constants/CatalogErrors`.
   - Requests/responses/validators per area (validators reuse the domain's max lengths).
   - Change password: `IAccountService.ChangePasswordAsync`, `ChangePasswordRequest` + validator.
3. **Infrastructure**
   - `Configurations/CategoryConfiguration`, `ProductConfiguration` (converters, lengths, unique index on
     `Category.Name`, FK `Restrict`, `RowVersion`, index on `Product.Name`).
   - `Repositories/ProductRepository : Repository<Product>, IProductRepository`.
   - Migration **`AddCatalog`** (`dotnet ef migrations add` or `Add-Migration` in the Package Manager Console).
4. **Web – Admin** (views from eShopAzure, adapted): categories (list with product count, search, paging;
   create/edit; delete with confirmation), products (list with search, category and status filter, paging;
   create/edit; show/hide), change password, menu sections *Catalog* and *Account*, dashboard counters.
   Friendly message on a concurrency conflict.
5. **Web – Customer**: home page = catalog (active products, search, category chips, paging), product details page.
6. **Tests**
   - Domain: value objects (limits, rounding), `Category`, `Product` (stock never below 0, activate/deactivate).
   - Application: services with hand-written fakes of `IRepository<T>` / `IUnitOfWork` (not found, duplicate name,
     category with products, domain error → `Result`).
   - Integration:
     - **`Repository<T>` on `Category`** (deferred from Phase 1): add + get, `GetAsync`/`GetPagedAsync` with selector,
       filter and order, `ExistsAsync`, remove.
     - **`AuditInterceptor`**: `CreatedAtUtc` on insert, `UpdatedAtUtc` on update, `CreatedAtUtc` unchanged.
     - Unique category name → `Duplicate`; deleting a category with products is refused; product concurrency conflict.
     - Admin pages (create/edit/hide), anonymous cannot reach `/Admin`, customers see only active products,
       filter by category, hidden product details → 404.

## Out of scope
Product images (Phase 3), discounts (Phase 6), reviews and ratings (Phase 4), basket and orders (Phase 5).

## Done when
- Admin can change their password; the old one no longer works.
- Admin can create, rename and delete (empty) categories, and create, edit, hide and show products.
- An anonymous visitor sees only active products, can search, filter by category and open details.
- `dotnet run` applies `AddCatalog` locally; 0 warnings; all tests pass (integration twice); the pipeline is green.

## Status
- 2026-11-09: plan written and **approved** (all seven decisions); folder name `Domain/Entities` confirmed.
- 2026-11-09: code done. Build 0 warnings; Domain 35, Application 42, integration 35 tests green (integration twice).
  Migration `AddCatalog` created with `dotnet ef migrations add`; applied on the next `dotnet run`.
- 2026-11-09: pushed; pipeline green. **Phase 2 is done.**

### Differences from the plan
| What | Why |
|---|---|
| **Decision 1 changed**: value objects are **owned types** (`OwnsOne`, like the older eShop project), not value converters. Approved by the owner on 2026-11-09. | A spike showed that EF Core cannot translate `Name.Value.Contains(...)` or `OrderBy(Name.Value)` through a value converter (search and sorting would fail). Complex types cannot carry the unique index. Owned types give plain columns, working queries and the unique index. |
| `AuditInterceptor` also treats a replaced owned value as a change (`HasChangedOwnedValue`) | With owned types, `Rename` only marks the owned entry; the owner stays "Unchanged". eShop misses this; tested in `CatalogPersistenceTests`. |
| No shared `StockQuantity.Zero` instance | EF Core tracks an owned instance per owner; two products must not share one. |
| `IRepository<T>.CountAsync` added | Dashboard counters without loading a page of rows. |
| `Product.Create` / `MoveToCategory` take a `Category` entity, not an id | Plain monolith: the navigation is set together with the key; the service loads the category (which also checks it exists). |
| Product create redirects to the list (eShopAzure went to the edit page for the image) | No images until Phase 3. |
