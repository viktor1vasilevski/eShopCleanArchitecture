# 0001 – A plain monolith with one `AppDbContext`

**Status:** Accepted, 2026-11-09 (before Phase 1).

## Context
The sibling project eShopAzure builds the same shop as a *modular* monolith: four contexts (one schema each), ids
instead of foreign keys between modules, contracts such as `ICatalogProductLookup`, and compensation when a checkout
spans two modules. This project exists to make the other side of that trade-off concrete.

## Decision
- One ASP.NET Core MVC application, one database, **one `AppDbContext`** (schema `dbo`), which is also the Identity
  context (`IdentityDbContext<AppUser>`) and the OpenIddict store.
- Entities reference each other with **navigation properties and foreign keys** (`OrderLine.Product`,
  `Review.Customer`, `Order.Customer`).
- A use case saves everything it changed in **one `SaveChanges`** – one transaction.
- One set of migrations (`Infrastructure/Migrations`), one migration bundle in the pipeline.

## Consequences
- Checkout is one transaction: stock, order and basket are saved together or not at all – no reservation, no
  compensation.
- Reading another area is a navigation or a projection; no contracts, no copies (the display name is stored once).
- Account deletion is one `DELETE` that the database cascades.
- The price: any code can reach any table. The boundaries that the modular version gets from separate contexts must
  come from discipline and from tests ([0002](0002-clean-architecture-enforced-by-tests.md)).
- Splitting the app later would mean cutting foreign keys first.

## Alternatives
- **Modular monolith** (eShopAzure) – clearer ownership, more code and more failure modes for this size.
- **Microservices** – a distributed system for a one-person shop; rejected outright.

## Links
[`OVERVIEW.md`](../OVERVIEW.md) (decisions 1–6, "Plain vs modular"), [`architecture.md`](../architecture.md) §2.
