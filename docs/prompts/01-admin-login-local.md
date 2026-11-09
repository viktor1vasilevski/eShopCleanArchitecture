# Phase 1 – Solution skeleton and admin login (local)

Read [`docs/OVERVIEW.md`](../OVERVIEW.md) first. This phase lays the foundations every later phase builds on,
so it is small in features but sets the conventions.

## Goal
I can run the app locally, log in as an admin with an e-mail and password **I set myself**, and see a protected
Admin dashboard. The solution already has the layers, the base classes for rich entities, the single
`AppDbContext`, the generic repository and the test projects – ready for the catalog in Phase 2.

## Learning focus
- How a **plain monolith** is laid out in Clean Architecture: one `AppDbContext` that will hold every table.
- The **generic repository + unit of work** shape (decision 1), before there is a real entity to use it.
- Base classes for **rich entities without aggregates** (`Entity`, `DomainException`).

## Decisions (approved 2026-11-09)
| Question | Proposal | Why |
|---|---|---|
| Identity in the same context? | Yes: `AppDbContext : IdentityDbContext<AppUser>`, one schema (`dbo`). | Plain monolith: one context, one migration history. Later `Order.Customer` can be a real navigation to `AppUser`. |
| Where do `IRepository<T>` / `IUnitOfWork` live? | Interfaces in **Application/Interfaces**, implementations in **Infrastructure/Repositories**. | Domain stays free of persistence; Application has no EF reference (decision 1). |
| Generic repository already in Phase 1? | The **code** yes (interfaces, `Repository<T>`, open-generic registration, `Entity`); its **tests** in Phase 2, on the first real entity (`Category`). | Nothing to persist yet besides Identity; testing it on a real entity is more meaningful than on a fake one. |
| `Entity` base class | `Id` (`Guid`, set in the constructor with `Guid.CreateVersion7()` – ordered, index friendly), `CreatedAtUtc`, `UpdatedAtUtc` (set by an EF interceptor). | Same audit behaviour as eShopAzure, in one place. |
| Copy from eShopAzure (decision 6) | `_Layout`, `_AdminLayout` (sidebar + offcanvas), `site.css`, `admin.css`, Login / AccessDenied views, `Result`/`Error`, `DomainException`, test factory idea. Renamed to `eShopMonolith`. | The look and the small helpers are not what this project is about. |
| CI pipeline in Phase 1? | Yes: `azure-pipelines.yml` with **build + tests only** (no deploy, no Azure resources). Free (Microsoft-hosted minutes). | Every push is checked from the start; deployment comes with the Azure phase. |

## Build
1. **Solution** `eShopMonolith.slnx` (.NET 10, `global.json` like eShopAzure):
   - `src/eShopMonolith.Domain` – no package references.
   - `src/eShopMonolith.Application` – references Domain; FluentValidation. **No EF Core.**
   - `src/eShopMonolith.Infrastructure` – EF Core SQL Server, Identity EF stores.
   - `src/eShopMonolith.Web` – ASP.NET Core MVC.
   - `tests/eShopMonolith.Domain.Tests`, `tests/eShopMonolith.Application.Tests`, `tests/eShopMonolith.IntegrationTests`.
2. **Domain**: `Primitives/Entity`, `Exceptions/DomainException` (with an error code), `Constants/Roles`.
3. **Application**: `Interfaces/IRepository<T>` (`GetByIdAsync`, `GetAsync` with selector, `GetPagedAsync`,
   `ExistsAsync`, `Add`, `Remove`), `Interfaces/IUnitOfWork`, `Responses/Shared/Result`, `Error`, `PagedResult`.
4. **Infrastructure**:
   - `Context/AppDbContext : IdentityDbContext<AppUser>, IUnitOfWork`; `Identity/AppUser` (display name, registered at).
   - `Repositories/Repository<T>`; open-generic registration `IRepository<> → Repository<>`.
   - `Interceptors/AuditInterceptor` (UTC timestamps).
   - First migration `InitialCreate` (Identity tables) in `Migrations/`.
   - `Seed/IdentitySeeder`: roles `Admin`, `Customer`; admin from `Seed:Admin:Email` / `Seed:Admin:Password`
     (User Secrets), only if no admin exists; missing keys → warning, **no default password**.
   - `Extensions/DatabaseInitializerExtensions.MigrateAndSeedAsync` (Development only on startup).
5. **Web**: `/Account/Login`, `/Account/Logout` (POST), `/Account/AccessDenied`; `Areas/Admin` with
   `AdminControllerBase` (`[Area("Admin")]`, `[Authorize(Roles = Roles.Admin)]`) and `DashboardController`
   ("Hello, {name}"); anti-forgery on all forms; password policy min 8 characters, lockout after 5 attempts;
   en-US culture; `/health` and `/health/ready` (database).
6. **Tests**:
   - Domain: `Entity` gets an id; `DomainException` carries its code.
   - Integration (Testcontainers SQL Server): anonymous `/Admin/Dashboard` → login; seeded admin logs in and sees
     the dashboard; wrong password fails; seeding twice creates one admin; `/health/ready` is healthy.
7. **Docs**: `README.md` (local setup), `CLAUDE.md`, `docs/architecture.md`, `docs/ways-of-working.md`,
   `docs/testing.md` – based on eShopAzure, adapted to the plain monolith.
8. **CI**: `azure-pipelines.yml` – restore → build (0 warnings) → unit tests → integration tests.

## Local setup I will do
```powershell
cd src/eShopMonolith.Web
dotnet user-secrets set "Seed:Admin:Email" "<my email>"
dotnet user-secrets set "Seed:Admin:Password" "<my password>"
dotnet run
```
Database: local SQL Server, database **`eShopMonolith`** (Windows auth) – separate from eShopAzure's database.

## Owner steps (one-time)
- Create the repo in Azure DevOps (the assistant prepares the command), then `git init` + first push.
- After the first push: create the pipeline from `azure-pipelines.yml` in the portal.

## Out of scope
Customer registration (Phase 4), catalog (Phase 2), anything in Azure (Phase 8).

## Done when
- `dotnet run` creates the database and my admin; I can log in and out; `/Admin/Dashboard` needs the Admin role.
- 0 build warnings; all tests pass (integration tests twice); the pipeline is green.
- No secrets anywhere in the repo.

## Status
- 2026-11-09: plan written and **approved** with all three proposed decisions (Identity in the same `AppDbContext`
  in `dbo`; generic repository code now, its tests in Phase 2; CI with build + tests only).
- 2026-11-09: code done. Build 0 warnings; Domain 5, Application 20, integration 11 tests green (integration twice).

### Differences from the plan
| What | Why |
|---|---|
| `Directory.Build.props` with `TreatWarningsAsErrors` | "0 warnings" is enforced by the build (locally and in CI), not by discipline. |
| `System.Security.Cryptography.Pkcs` pinned to 10.0.14 in Infrastructure | SqlClient pulls in 9.0.11 with known vulnerabilities (NU1902/NU1903 fail the build). Same pin as eShopAzure. |
| Area route `{area}/{controller=Dashboard}` | `/Admin` opens the dashboard; after login the admin is redirected to `/Admin` (same page as `/Admin/Dashboard`). |
| `IUnitOfWork.SaveChangesAsync` returns `Result` (explicit implementation on `AppDbContext`) | EF Core/Identity keep the normal `SaveChangesAsync`; Application gets `Duplicate` / `InUse` / `ConcurrencyConflict` without EF types. |
| Extra tests: Application (`Result`, `PagedRequest`, `LoginRequestValidator`), logout, non-admin → access denied, friendly 404, `IUnitOfWork` is the same instance as `AppDbContext` | Cover the behaviour that exists now. |
| No register link / customer pages; admin menu only Dashboard + View shop | Links to pages that do not exist yet would 404; the menu grows with the phases. |

### Not done yet (owner)
- ~~Visual check in the browser~~ – done 2026-11-09: database, tables, roles and admin created on `dotnet run`; login works.
- ~~Create the Azure DevOps repo, first push, pipeline~~ – done 2026-11-09: first pipeline run (#269) green in ~1.5 min.

**Phase 1 is done.**
- Tests of `Repository<T>` and `AuditInterceptor` come in Phase 2 with `Category` (as decided).
