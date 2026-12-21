# 0004 – Rich entities without aggregates; value objects as owned types

**Status:** Accepted, Phases 1–5. Complex types weighed and postponed on 2026-12-21 (see *Alternatives*).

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
- An owned type is tracked like a small entity of its own. Two things follow:
  - Replacing a value (`Price = UnitPrice.Create(15m)`) shows up as a *Deleted* and an *Added* owned entry, while the
    owner stays *Unchanged*. `AuditTrailInterceptor.OwnedChangesByOwner` pairs them back into one change.
  - One value-object instance must not be shared by two owners: `OrderLine` creates new instances.

## Alternatives
- **Anemic entities + services with the rules** – rules spread over services, harder to test.
- **Aggregates with id-only references** – the modular sibling's approach; see 0001.
- **Complex types** (`ComplexProperty`, EF Core 8+) – what EF Core now recommends for value objects. A value is a
  plain part of its owner: a change makes the owner *Modified* with the old and new values, and instances may be
  shared. That would remove the pairing in the audit interceptor and the "no sharing" rule.
  - Postponed because EF Core 10 cannot index a property inside a complex type. `Category.Name` needs its unique index
    (it turns two simultaneous saves into `CommonErrors.Duplicate`), and `Product.Name` has one for search and sorting.
  - EF Core 11 adds such indexes, but it needs .NET 11.
  - A mix (complex types for eight value objects, owned types for the two names) would keep the pairing code. So would
    an index the model does not know about, which would also let the model and the database drift apart.
  - **Revisit** when the project moves to the next LTS (.NET 12) or earlier to .NET 11. The column names are set
    explicitly (`HasColumnName`), so the switch should need no schema change. The migration must prove that by being
    empty.

## Links
[`architecture.md`](../architecture.md) §4. EF Core:
[what's new in 10](https://learn.microsoft.com/ef/core/what-is-new/ef-core-10.0/whatsnew) (complex types, optional
ones), [what's new in 11](https://learn.microsoft.com/ef/core/what-is-new/ef-core-11.0/whatsnew) (indexes on their
properties).
