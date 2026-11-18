# 0004 – Rich entities without aggregates; value objects as owned types

**Status:** Accepted, Phases 1–5.

## Context
DDD aggregates draw consistency boundaries and forbid references across them – that is what the modular sibling does
between modules. Inside one context with one transaction per use case ([0001](0001-plain-monolith-one-dbcontext.md)),
those boundaries cost more than they protect.

## Decision
- **Rich entities**: private setters, a private constructor for EF, a static `Create` factory, intent-named methods
  (`ChangePrice`, `Ship`, `Cancel`), invariants inside the entity. An entity is never in an invalid state.
- **No aggregates**, but an entity **owns its child collections**: `Order` adds its own `OrderLine`s, `Basket` its
  `BasketItem`s; the collections are exposed read-only. Navigations to other entities are allowed.
- Base class `Primitives/Entity`: `Id`, `CreatedAtUtc`, `UpdatedAtUtc` (filled by `AuditInterceptor`).
- **Value objects** (`CategoryName`, `UnitPrice`, `StockQuantity`, `Rating`, `DeliveryAddress`, `ProductImage`, …) are
  sealed and immutable, validated in their `Create`, stored as EF **owned types** (plain columns of the owner).
- The database repeats the key rules as CHECK constraints (`Stock >= 0`, `Price > 0`, …).

## Consequences
- `Order.Place` checks every line and decreases stock through `OrderLine.Product` in the same save.
- Queries use `.Value` (`p.Name.Value.Contains(search)`); value converters were rejected because EF Core cannot
  translate `Contains`/`OrderBy` through them.
- `DomainConventionTests` enforce no public setters or constructors, sealed and immutable value objects.

## Alternatives
- **Anemic entities + services with the rules** – rules spread over services, harder to test.
- **Aggregates with id-only references** – the modular sibling's approach; see 0001.

## Links
[`architecture.md`](../architecture.md) §4.
