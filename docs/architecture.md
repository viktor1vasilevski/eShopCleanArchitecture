# Architecture

eShopMonolith is a **plain monolith**: one ASP.NET Core MVC app, one database context, one transaction per use
case. Inside, it follows **Clean Architecture** (dependencies point inwards) and DDD tactical patterns
**without aggregates**. Compare with [eShopAzure](../../eShopAzure/docs/architecture.md), the modular version of
the same shop.

## 1. Layers (projects)

```
eShopMonolith.Web ──► eShopMonolith.Infrastructure ──► eShopMonolith.Application ──► eShopMonolith.Domain
        └──────────────────────────────────────────────►┘
```

| Project | Contains | May reference |
|---|---|---|
| `Domain` | Entities, value objects, enums, domain rules, `DomainException`. | nothing |
| `Application` | Use cases (services), interfaces (`IRepository<T>`, specific repositories, `IUnitOfWork`), requests/responses, validators, errors. | Domain, FluentValidation. **No EF Core, no Dapper, no ASP.NET Core, no `IConfiguration`.** |
| `Infrastructure` | `AppDbContext`, configurations, migrations, repositories, Identity, interceptors, seeding. | Application, Domain |
| `Web` | Controllers, views, view models, Program.cs, rate limiting, health checks. | Application, Infrastructure (DI only) |

Controllers are thin: map the form to a request, validate, call one service, map the `Result` to a view or redirect.

## 2. One context, one transaction

| | eShopAzure (modular) | eShopMonolith (plain) |
|---|---|---|
| Contexts | 4, one schema each | **1** `AppDbContext`, schema `dbo` |
| Identity | its own context | **the same** context (`IdentityDbContext<AppUser>`) |
| References | ids only, no cross-module keys | **navigations and foreign keys** (`Order.Customer → AppUser`) |
| Reading other data | contracts (`ICatalogProductLookup`) | directly, through a navigation or a projection |
| Saving | one unit of work per module, compensation | **one** `IUnitOfWork.SaveChangesAsync` = one transaction |
| Migrations | one set per context | one set (`Infrastructure/Migrations`) |

`AppDbContext` *is* the `IUnitOfWork` (registered as the same scoped instance). Every repository in a request
shares that instance, so whatever a use case changed is written together or not at all.
`IUnitOfWork.SaveChangesAsync` is an explicit interface implementation: EF Core and Identity keep the normal
`SaveChangesAsync` (row count), while the application gets a `Result` and never sees EF Core types. Expected SQL
errors become `CommonErrors`: unique index → `Duplicate`, foreign key → `InUse`, concurrency → `ConcurrencyConflict`.

## 3. Data access (decision 1)

```
Application                         Infrastructure
IRepository<T>          ◄────────── Repository<T>            (open generic, every entity)
IOrderRepository : IRepository<Order> ◄── OrderRepository : Repository<Order>   (only when needed)
IUnitOfWork             ◄────────── AppDbContext
```

- **Writes**: `GetByIdAsync` (tracked) → call the entity's intent-named methods → `IUnitOfWork.SaveChangesAsync`.
  New entities: `Add`; deletes: `Remove`.
- **Reads**: `GetAsync` / `GetPagedAsync` with a `selector` that projects straight into a response.
  A projection can follow navigations (`p => p.Category.Name`) without `Include`, is not tracked and fetches only
  the columns it needs. Default order is by `Id` (creation order); paging always has a stable order.
- **Specific repository** only when an entity must be loaded **with** its children for a change
  (`Include`/`ThenInclude`, e.g. an order with its lines) or needs a special query (e.g. a conditional stock update).
  Expected for `Order`, `Basket`, `Product`. The `Include` stays in Infrastructure.
- Filters and orderings are LINQ expressions (`System.Linq`), not EF Core – Application stays free of EF Core.

## 4. Domain model
- **Rich entities**: private setters, private parameterless constructor for EF, a static factory (`Create`) and
  intent-named methods (`ChangePrice`, `Ship`). An entity is never in an invalid state.
- **No aggregates**, but an entity owns its child collections (`Order` adds its own lines; the collection is
  exposed read-only).
- **Base class** `Primitives/Entity`: `Id` (`Guid.CreateVersion7()` – time-ordered, good for the clustered index,
  known before saving), `CreatedAtUtc`, `UpdatedAtUtc`. The timestamps have private setters and are filled by
  `AuditInterceptor` using `TimeProvider`. All times are **UTC** (`UtcDateTimeConverter` on every `DateTime`).
- Broken rules throw `DomainException(code, message)`.
- Enums never use `0` as a meaningful value.

## 5. Application layer
- Services return **`Result` / `Result<T>`** with `Error(Code, Message)` for expected failures.
- Errors are static members of `*Errors` classes (`AccountErrors`, `CommonErrors`, …).
- Input is checked twice on purpose: **FluentValidation** (shape, friendly messages) and the **domain** (the real rules).
- `PagedRequest` clamps page and page size instead of rejecting them.

## 6. Infrastructure
- One `IEntityTypeConfiguration<T>` per entity in `Configurations/` (picked up by `ApplyConfigurationsFromAssembly`).
- Identity: `AppUser : IdentityUser` (display name, registration date) in the same context. `AccountService` wraps
  `SignInManager`/`UserManager`. Password: min. 8 characters; lockout after 5 failed attempts for 15 minutes.
- `IdentitySeeder`: roles `Admin`, `Customer`; the admin only from `Seed:Admin:Email` / `Seed:Admin:Password`, only if
  no admin exists; missing settings → warning, never a default password. The e-mail is not logged.
- Migrations run automatically only in `Development` (`MigrateAndSeedAsync`).
- `DesignTimeDbContextFactory` lets the EF tools work without the web app's configuration.

## 7. Web
- Shop pages in the root; admin pages in `Areas/Admin` (`AdminControllerBase` requires the `Admin` role).
  The area route defaults to the dashboard, so `/Admin` and `/Admin/Dashboard` are the same page.
- Global anti-forgery filter on every unsafe method; local-only redirects.
- Post/Redirect/Get with TempData messages (`TempDataKeys`); one fixed culture (`en-US`).
- Friendly status pages (`/Home/HttpStatus`, 404/429).
- Health: `/health` (liveness, no dependencies) and `/health/ready` (database).
- Rate limiting: `auth` policy on login (per IP).

## 8. Folder conventions

```
Domain/         Entities/  ValueObjects/  Enums/  Exceptions/  Primitives/  Constants/
Application/    Interfaces/  Services/  Requests/<Area>/  Responses/<Area>/  Validations/<Area>/  Constants/  Extensions/
Infrastructure/ Context/  Configurations/  Migrations/  Repositories/  Services/  Identity/  Interceptors/
                Converters/  Options/  Seed/  Extensions/
Web/            Controllers/  Areas/Admin/{Controllers,Models,Views}  Models/<Area>/  Views/  Extensions/  Options/
```
