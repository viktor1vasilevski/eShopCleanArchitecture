# 0003 – No EF Core in Application: `IRepository<T>`, specific repositories, `IUnitOfWork`

**Status:** Accepted, 2026-11-09 (decision 1 in `OVERVIEW.md`).

## Context
Application services need to load, query and save entities. Using `DbContext` directly is the shortest path, but it
ties the use cases to EF Core and makes them hard to test without a database.

## Decision
- A generic **`IRepository<T>`** (Application) implemented once by `Repository<T>` (Infrastructure, open generic):
  tracked reads for writes (`GetByIdAsync`, `FindAsync`), and projected reads (`FirstOrDefaultAsync`, `GetAsync`,
  `GetPagedAsync`, `CountAsync`) with a `selector` – projections follow navigations without `Include`.
- A **specific repository** only where an entity must be loaded with its children (`Include`) or needs EF Core
  directly: `IProductRepository`, `IReviewRepository`, `IDiscountRepository`, `ICategoryRepository` (row versions),
  `IBasketRepository`, `IOrderRepository` (lines, order number sequence), `IOutboxRepository` (the claim, forgetting one message).
- **`IUnitOfWork` = `AppDbContext`** (same scoped instance). `SaveChangesAsync` returns a `Result`; unique index,
  foreign key and concurrency errors become `CommonErrors`. `ExecuteInTransactionAsync` when Identity saves on its own.
  After a commit without an answer it asks the use case's `isCommitted` before it repeats the work (added 2026-12-23).
- Filters and orderings are `System.Linq` expressions, not EF Core.

## Consequences
- Application tests use `FakeRepository<T>` and `FakeUnitOfWork`. Their limit: they run LINQ in memory, so query
  translation, case-insensitivity and constraints are proven only by integration tests (`testing.md`).
- `Include` lives in Infrastructure only.
- Little code for the simple entities; a specific repository is a visible signal that an entity is special.

## Alternatives
- **`DbContext` in Application** – simpler, breaks [0002](0002-clean-architecture-enforced-by-tests.md).
- **Specification pattern** – more abstraction than this size needs.
- **Dapper for reads** – a second data-access style; projections already fetch only the needed columns.

## Links
[`architecture.md`](../architecture.md) §3, [`21-account-rules-to-application.md`](../prompts/21-account-rules-to-application.md).
