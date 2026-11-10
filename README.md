# eShopMonolith

A learning project: an ASP.NET Core MVC web shop (.NET 10) built as a **plain monolith** – one database context,
navigations between entities, one transaction per use case – to compare with its modular sibling
[eShopAzure](../eShopAzure). See [`docs/OVERVIEW.md`](docs/OVERVIEW.md) for the big picture and `docs/prompts/` for
each phase. How we work: [`docs/ways-of-working.md`](docs/ways-of-working.md) · Architecture:
[`docs/architecture.md`](docs/architecture.md) · Tests: [`docs/testing.md`](docs/testing.md) · Rules for AI
assistants: [`CLAUDE.md`](CLAUDE.md).

## Solution layout

| Project | Purpose |
|---|---|
| `src/eShopMonolith.Domain` | `Entities/` (`Category`, `Product`, `Customer`, `Review`, `Basket`, `Order`), `ValueObjects/`, `Enums/`, `Primitives/` (`Entity`, `ValueObject`), `Exceptions/` (`DomainException` with codes), `Constants/Roles`. No dependencies. |
| `src/eShopMonolith.Application` | `Interfaces/` (`IRepository<T>`, specific repositories, `IUnitOfWork`, services), `Services/`, `Requests/`, `Responses/` (`Result`/`Error`/`PagedResult`), `Validations/` (FluentValidation), `Constants/` (errors), `Helpers/`. **No EF Core.** |
| `src/eShopMonolith.Infrastructure` | `Context/AppDbContext` (the only context, also the unit of work), `Configurations/` (EF mappings), `Repositories/`, `Interceptors/` (audit), `Storage/` (Blob Storage for images), `HealthChecks/`, `Identity/`, `Seed/`, `Services/AccountService`, `Migrations/`. |
| `src/eShopMonolith.Web` | MVC app: the shop (catalog, product pages with reviews, basket, checkout, my orders), `/Account/*` (login, register), `/Profile` (name, password, my reviews, delete account), the `Admin` area (dashboard, categories, products, reviews, orders, customers, change password), `/health`, `/health/ready`. |
| `tests/eShopMonolith.ArchitectureTests` | The architecture rules as tests (NetArchTest + reflection): layer dependencies, rich entities, internal implementations, thin controllers. |
| `tests/eShopMonolith.Domain.Tests` | Fast unit tests for entities and value objects. |
| `tests/eShopMonolith.Application.Tests` | Fast unit tests for validators and services (with in-memory fakes of the repositories). |
| `tests/eShopMonolith.IntegrationTests` | xUnit + WebApplicationFactory + Testcontainers SQL Server: pages, Identity and EF end to end. |

## Prerequisites

- .NET 10 SDK
- SQL Server installed locally (default instance `.`), reachable with Windows authentication
- Azurite (blob storage emulator; ships with Visual Studio)
- Docker Desktop (only for running the integration tests)

## Local setup

The connection string lives in `src/eShopMonolith.Web/appsettings.Development.json`
(`Server=.;Database=eShopMonolith;Trusted_Connection=True`, no password) – a separate database from eShopAzure's.
Change `Server=` if your instance is named differently, e.g. `.\SQLEXPRESS`.

Set the admin credentials in **User Secrets** (stored outside the repo, in your user profile):

```powershell
cd src/eShopMonolith.Web
dotnet user-secrets set "Seed:Admin:Email" "<your email>"
dotnet user-secrets set "Seed:Admin:Password" "<your password>"
dotnet run
```

On startup in `Development` the app applies the EF migrations (creating the `eShopMonolith` database),
creates the `Admin` and `Customer` roles, and creates the admin user **only if no admin exists yet**.
If either secret is missing, a warning is logged and no admin is created – there is no default password.

The password must satisfy the Identity policy: at least 8 characters, with an uppercase letter, a lowercase letter,
a digit and a non-alphanumeric character. After 5 failed logins the account is locked for 15 minutes.

Then open the URL printed by `dotnet run` (`http://localhost:5214`), click **Log in**, and you land on the admin
dashboard (`/Admin`).

### Product images (Azurite)

Images are stored in Blob Storage. Locally the app uses **Azurite** (`UseDevelopmentStorage=true` in
`appsettings.Development.json`, the emulator's well-known address – not a secret). Start it before the app:

- Start it yourself, e.g. the copy that ships with Visual Studio (the project has an Azurite connected service in
  `Properties/serviceDependencies.json`, but on the owner's machine VS does not start it automatically):
  `"C:\Program Files\Microsoft Visual Studio\18\Community\Common7\IDE\Extensions\Microsoft\Azure Storage Emulator\azurite.exe" --location %LOCALAPPDATA%\Azurite`
- or `npm install -g azurite` / the VS Code Azurite extension.

If you see *"The API version … is not supported"*, start Azurite with `--skipApiVersionCheck` (or update it).
The app also starts without Azurite; only images fail and `/health/ready` reports `Unhealthy`.
Images are served by the app at `/images/products/{productId}/{imageId}` (the container itself stays private).

### Order e-mails

Placing, shipping and cancelling an order writes an e-mail to the outbox (`OutboxMessages`), in the same transaction as
the order. A background service in the app sends it within a few seconds. Locally `Email:Endpoint` is not set, so the
e-mail is only logged – the subject, never the address: `[log-only e-mail] "We received your order 2026-001000"`.
In Azure, `Email:Endpoint` is set by Bicep and the e-mails go out through Azure Communication Services.

### Telemetry locally (optional)

The app is instrumented with OpenTelemetry (traces, metrics, logs). Nothing is exported unless configured. To see
the traces of your own clicks, start the **Aspire Dashboard** in a throw-away container and run the launch profile
**`http + telemetry`** (it sets `OTEL_EXPORTER_OTLP_ENDPOINT=http://localhost:4317`):

```powershell
docker run --rm -d --name aspire-dashboard -p 18888:18888 -p 4317:18889 `
  -e DOTNET_DASHBOARD_UNSECURED_ALLOW_ANONYMOUS=true mcr.microsoft.com/dotnet/aspire-dashboard:latest
dotnet run --project src/eShopMonolith.Web --launch-profile "http + telemetry"
# http://localhost:18888 → Traces / Metrics / Structured logs.   Stop it: docker stop aspire-dashboard
```
Anonymous access is fine only on your own machine (the dashboard listens on localhost). In Azure the same data goes
to Application Insights ([`docs/azure-setup.md`](docs/azure-setup.md#telemetry-application-insights-phase-9)).

> Changing the secrets later does **not** change an existing admin. To start over locally, drop the database
> (`dotnet ef database drop -p src/eShopMonolith.Infrastructure -s src/eShopMonolith.Web`) and run again.

## Tests

```powershell
dotnet test eShopMonolith.slnx
```

Docker must be running: the integration tests start disposable SQL Server and Azurite containers (they never touch
your local database or Azurite data) and generate a random admin password per run. Details: [`docs/testing.md`](docs/testing.md).

## Packages and code quality

- **Versions live in one file**: [`Directory.Packages.props`](Directory.Packages.props) (Central Package Management).
  A project only names the package: `<PackageReference Include="xunit" />`.
- **Lock files** (`packages.lock.json`, one per project) record the exact package graph; the pipeline restores with
  `--locked-mode` and fails if they are out of date. After adding or updating a package:
  ```powershell
  # 1. add/change the <PackageVersion> in Directory.Packages.props (and the <PackageReference> in the project)
  dotnet restore eShopMonolith.slnx --force-evaluate   # 2. refresh the lock files
  # 3. commit Directory.Packages.props, the .csproj and the changed packages.lock.json files together
  ```
  The file-based script `scripts/grant-sql-access.cs` (run by the pipeline) uses the same central versions; its lock
  file is `scripts/grant-sql-access.packages.lock.json`, refreshed with
  `dotnet restore scripts/grant-sql-access.cs --force-evaluate`. In the pipeline its restore is locked as well.
- **NuGet Audit**: a package with a known vulnerability (also a transitive one) fails the build.
- **Analyzers**: .NET analyzers (`latest-recommended`) and a few style rules from [`.editorconfig`](.editorconfig) run
  in every build; warnings are errors. Every rule that is switched off is commented there with the reason.

## Security headers

Every response carries a strict **Content Security Policy** (only scripts and styles from our own files, no inline
code) and the usual browser protections (`nosniff`, `Referrer-Policy`, `X-Frame-Options`, `Permissions-Policy`,
`Cross-Origin-Opener-Policy`) – `src/eShopMonolith.Web/Security/SecurityHeaders.cs`. So in views:
JavaScript goes to `wwwroot/js`, styles to `wwwroot/css`, and a confirm dialog is `<form data-confirm="Sure?">`.
An architecture test fails the build on `<script>` without `src`, `on…=` attributes or `style=`.

## Migrations

One context (`AppDbContext`), one schema (`dbo`), one migrations folder:

```powershell
dotnet tool restore
dotnet ef migrations add <Name> -p src/eShopMonolith.Infrastructure -s src/eShopMonolith.Web -o Migrations
```
Or in Visual Studio's Package Manager Console (default project `eShopMonolith.Infrastructure`, startup project
`eShopMonolith.Web`): `Add-Migration <Name>` and `Update-Database`.

Locally (`Development`) the migrations are applied on startup. In Azure the app never migrates: the pipeline builds
one **migration bundle** and applies it before deploying the app.

## CI/CD and Azure

`azure-pipelines.yml`:
- **Build** (every push and pull request to `main`): restore → build (warnings are errors) → unit tests → integration
  tests → publish the web app → EF migration bundle. Unit and integration tests appear as two test runs under **Tests**.
- **Deploy_Dev** (push to `main` only, after Build): Bicep (`infra/main.bicep`) → migration bundle →
  `scripts/grant-sql-access.cs` (the app identity's database user) → deploy the web app → smoke test `/health`.

In Azure the app reads Key Vault (`KeyVault:Uri`) and seeds roles + the admin on startup from the Key Vault secrets
`Seed--Admin--Email` / `Seed--Admin--Password`. No keys or passwords anywhere: managed identity + Entra auth.
Bootstrap, costs (~0) and teardown: [`docs/azure-setup.md`](docs/azure-setup.md).
