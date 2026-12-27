# eShopCleanArchitecture

[![Build status](https://dev.azure.com/viktorvasilevski2/E/_apis/build/status/28?branchName=main)](azure-pipelines.yml)

A Clean Architecture monolith – one application, deployed as a whole, with its code split into Domain, Application,
Infrastructure and Web layers; in the code, the solution and its projects are named **eShopMonolith**, because the
project started out as a plain (non-modular) monolith.

The application is a web shop built with ASP.NET Core MVC (.NET 10), with one database and one transaction per use case.
Customers browse, review and buy products (pay on delivery, or online in PayPal's sandbox); the admin manages the shop in a separate admin area or by
talking to Claude through a remote MCP server. It runs locally on SQL Server and Azurite, and in Azure on free-tier
resources.

**What it shows**

- **Clean Architecture** – four layers with dependencies pointing inwards, enforced by architecture tests
- **Rich domain model** – entities with private setters, factories and intent-named methods that protect their own rules
- **Transactional outbox** – an order and its e-mail are saved in one transaction; a background service sends the e-mail
- **Online payment** – PayPal's sandbox behind a port: lost answers, crossing requests and refunds without a common
  transaction; a webhook that believes nobody; card fields the shop cannot read, charged only after 3-D Secure
- **Audit trail** – who changed what, when and how (browser, Claude, background), in the same transaction
- **MCP server with OAuth 2.1** – the admin use cases as tools for Claude; access needs an admin with two-factor sign-in
- **Search by meaning** – embeddings from Azure OpenAI in a `vector` column of the same SQL database, made in the
  background; the search falls back to names when the model is not there
- **Azure without secrets in the code** – a managed identity for SQL, Blob Storage, Key Vault, e-mail, telemetry and
  Azure OpenAI
- **CI/CD** – Azure Pipelines builds and tests code changes, then deploys `main` with Bicep and an EF Core migration bundle
- **Four kinds of tests** – architecture, unit, integration (real SQL Server in Testcontainers) and browser (Playwright)

It is also a learning project, built to compare this style with eShopAzure, the same shop as a modular monolith.

![Shop](docs/images/shop.png)

![Admin dashboard](docs/images/admin.png)

## Documentation
| Read | For |
|---|---|
| [`docs/study-guide.md`](docs/study-guide.md) | **start here to learn from the code**: tours through the code in reading order, with exercises |
| [`docs/OVERVIEW.md`](docs/OVERVIEW.md) | why the project exists, the roadmap of all phases |
| [`docs/architecture.md`](docs/architecture.md) | layers, data access, domain model, outbox, audit trail, security, observability |
| [`docs/adr/`](docs/adr/) | the key decisions, one record each |
| [`docs/testing.md`](docs/testing.md) | the four test projects and how to write tests |
| [`docs/configuration.md`](docs/configuration.md) | every setting, its default and who sets it |
| [`docs/mcp-server.md`](docs/mcp-server.md) | the MCP tools, OAuth, connecting Claude, adding a tool |
| [`docs/deployment.md`](docs/deployment.md) | the pipeline, configuration in Azure, migrations, rollback |
| [`docs/azure-setup.md`](docs/azure-setup.md) | Azure resources and costs, one-time bootstrap, admin account, telemetry |
| [`docs/troubleshooting.md`](docs/troubleshooting.md) | known problems and fixes |
| [`docs/ways-of-working.md`](docs/ways-of-working.md) | phases, branches, commits, pull requests, Definition of Done |
| [`docs/prompts/`](docs/prompts/) | the plan and status of each phase |
| [`CLAUDE.md`](CLAUDE.md) | rules for AI assistants |

## Solution layout

| Project | Purpose |
|---|---|
| `src/eShopMonolith.Domain` | `Entities/` (`Category`, `Product`, `Customer`, `Review`, `Basket`, `Order`, `Payment`, `Discount`, `OutboxMessage`), `Services/` (`PriceCalculator`), `ValueObjects/`, `Enums/`, `Primitives/` (`Entity`, `ValueObject`), `Exceptions/` (`DomainException` with codes), `Constants/Roles`. No dependencies. |
| `src/eShopMonolith.Application` | `Interfaces/` (`IRepository<T>`, specific repositories, `IUnitOfWork`, services), `Services/`, `Requests/`, `Responses/` (`Result`/`Error`/`PagedResult`), `Validations/` (FluentValidation), `Constants/` (errors), `Helpers/`. **No EF Core.** |
| `src/eShopMonolith.Infrastructure` | `Context/AppDbContext` (the only context, also the unit of work), `Configurations/` (EF mappings), `Repositories/`, `Interceptors/` (audit, outbox signal), `Background/` (the background work: outbox rounds and sweeps), `Messaging/` (e-mail senders), `Storage/` (Blob Storage for images), `HealthChecks/`, `Identity/` (incl. `IdentityAccounts`, the port the account rules use), `Seed/`, `Services/` (`CredentialService`, `TwoFactorService`, …), `Migrations/`. |
| `src/eShopMonolith.Web` | MVC app: the shop (catalog, product pages with reviews, basket, checkout, my orders), `/Account/*` (login, register), `/Profile` (name, password, my reviews, delete account), the `Admin` area (dashboard, categories, products, reviews, orders, customers, activity, two-factor sign-in, connected apps), `/mcp`, `/health`, `/health/ready`. |
| `tests/eShopMonolith.ArchitectureTests` | The architecture rules as tests (NetArchTest + reflection): layer dependencies, rich entities, internal implementations, thin controllers, MCP conventions, no inline code in views. |
| `tests/eShopMonolith.Domain.Tests` | Fast unit tests for entities and value objects. |
| `tests/eShopMonolith.Application.Tests` | Fast unit tests for validators and services (with in-memory fakes of the repositories). |
| `tests/eShopMonolith.IntegrationTests` | xUnit + WebApplicationFactory + Testcontainers SQL Server and Azurite: pages, Identity, EF, MCP end to end. |
| `tests/eShopMonolith.E2ETests` | A few paths in a real browser (Playwright, Chromium) against the app on Kestrel: JavaScript, CSP, cookies, redirects. |
| `tests/eShopMonolith.AiQualityTests` | The search by meaning and the shopping assistant against the real models; skipped unless `SemanticSearch__Endpoint` is set ([`docs/testing.md`](docs/testing.md#ai-quality-checks)). |
| `tests/eShopMonolith.TestSupport` | No tests: the test host and helpers shared by the integration and the browser tests. |

## Prerequisites

- .NET 10 SDK, the feature band in [`global.json`](global.json) (`10.0.4xx`, at least the patch named there). The
  pipeline installs exactly that version, so CI and your machine build with the same compiler and analyzers. To move
  to a newer SDK, change `global.json` – never only your machine.
- **SQL Server 2025** installed locally (default instance `.`), reachable with Windows authentication – 2025 is the
  first version with the `vector` type (search by meaning); the free Developer edition is enough
- Azurite (blob storage emulator; ships with Visual Studio)
- Docker Desktop (for the integration tests and the optional telemetry dashboard)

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
Changing the secrets later does **not** change an existing admin.

The password must satisfy the Identity policy: at least 8 characters, with an uppercase letter, a lowercase letter,
a digit and a non-alphanumeric character. After 5 failed logins the account is locked for 15 minutes.

Then open the URL printed by `dotnet run` (`http://localhost:5214`) and click **Log in**. The admin area needs
**two-factor sign-in**: the first time, you land on *Set up two-factor sign-in* – scan the QR code with an
authenticator app (Microsoft Authenticator, Google Authenticator, 1Password …), enter its code, and save the 10
recovery codes. From then on an admin sign-in asks for the password and the code from the app. Tick *Don't ask for a
code on this device for 30 days* on the code page to sign in with the password alone from that browser;
*Two-factor sign-in → Forget remembered devices* in the admin area takes that back for every device.

### Product images (Azurite)

Images are stored in Blob Storage. Locally the app uses **Azurite** (`UseDevelopmentStorage=true` in
`appsettings.Development.json`, the emulator's well-known address – not a secret). Start it before the app:

- Start it yourself, e.g. the copy that ships with Visual Studio (the project has an Azurite connected service in
  `Properties/serviceDependencies.json`, but on the owner's machine VS does not start it automatically):
  `"C:\Program Files\Microsoft Visual Studio\18\Community\Common7\IDE\Extensions\Microsoft\Azure Storage Emulator\azurite.exe" --location %LOCALAPPDATA%\Azurite`
- or `npm install -g azurite` / the VS Code Azurite extension.

The app also starts without Azurite; only images fail and `/health/ready` reports `Unhealthy`.
Images are served by the app at `/images/products/{productId}/{imageId}` (the container itself stays private).

An image chosen on the product form waits under `temp/` in the container until the product is saved. In Azure a
lifecycle rule deletes the ones never saved; Azurite has no such rule, so locally they stay. They are harmless; to
remove them, open the container `product-images` in Azure Storage Explorer (*Emulator & Attached*) and delete the
`temp` folder.

### E-mails

Placing (an online order: paying), shipping and cancelling an order writes an e-mail to the outbox (`OutboxMessages`) in the same transaction as
the order; the commit signals the app's background work, which sends it at once. Registration sends a link to confirm
the address (needed before the first order), and "Forgot your password?" sends a reset link (valid 1 hour); the links
start with `Shop:PublicBaseUrl`.

Locally `Email:Endpoint` is not set, so e-mails are only logged. **In Development only** the whole e-mail is logged,
so you can open the links from the console: `[log-only e-mail, Development] "Reset your password"`. In any other
environment only the subject is logged. In Azure the e-mails go out through Azure Communication Services.

### Online payment with PayPal's sandbox (optional)

Without keys the shop offers payment on delivery only. To try PayPal (test money, no real payment is possible), create a
REST app with a **Business** sandbox account and a **Personal** one as the buyer at
[developer.paypal.com](https://developer.paypal.com). The seller must be from a country where PayPal lets businesses receive
money (a US one works, one from North Macedonia did not). Then store the app's keys in User Secrets:

```powershell
dotnet user-secrets set "PayPalUs:ClientId" "<client id>" --project src/eShopMonolith.Web
dotnet user-secrets set "PayPalUs:ClientSecret" "<secret>" --project src/eShopMonolith.Web
```
Checkout then shows the *Pay with PayPal* and *Pay by card* buttons. PayPal's test cards, with any future date and any CVV:

| Card | What happens |
|---|---|
| 4868 7191 9682 9038 | paid |
| 4868 7191 6610 1368 | the bank asks for a code: 1234 |
| 4868 7191 5813 0060 | the bank does not confirm the customer, so nothing is charged |

An order that is not paid within an hour is cancelled while somebody uses the
shop. PayPal cannot send its messages to `localhost`, so a payment whose customer did not come back is found after an hour. In
Azure: [`docs/azure-setup.md`](docs/azure-setup.md#paypal-phase-48).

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

## Tests

```powershell
dotnet test eShopMonolith.slnx
.\scripts\coverage.ps1        # the same tests with code coverage; opens the report in the browser
```

Docker must be running: the integration and the browser tests start disposable SQL Server and Azurite containers
(they never touch your local database or Azurite data) and generate a random admin password per run. The first run of
the browser tests downloads Chromium (~150 MB, once per machine). Details: [`docs/testing.md`](docs/testing.md).

## Packages and code quality

- **Versions live in one file**: [`Directory.Packages.props`](Directory.Packages.props) (Central Package Management).
  A project only names the package: `<PackageReference Include="xunit" />`.
- **Lock files** (`packages.lock.json`, one per project) record the exact package graph; the pipeline restores with
  `--locked-mode` and fails if they are out of date. After adding or updating a package:
  ```powershell
  # 1. add/change the <PackageVersion> in Directory.Packages.props (and the <PackageReference> in the project)
  .\scripts\refresh-packages.ps1                       # 2. refresh the lock files
  # 3. commit Directory.Packages.props, the .csproj and the changed packages.lock.json files together
  ```
  The file-based script `scripts/grant-sql-access.cs` (run by the pipeline) uses the same central versions; its lock
  file is `scripts/grant-sql-access.packages.lock.json`, refreshed by the same command. In the pipeline its restore is
  locked as well.
- **Dependabot** opens pull requests with newer versions once a month ([`.github/dependabot.yml`](.github/dependabot.yml)).
  They are red until the lock files are refreshed:
  [`docs/ways-of-working.md`](docs/ways-of-working.md#package-updates).
- **NuGet Audit**: a package with a known vulnerability (also a transitive one) fails the build.
- **Analyzers**: .NET analyzers (`latest-recommended`) and a few style rules from [`.editorconfig`](.editorconfig) run
  in every build; warnings are errors. Every rule that is switched off is commented there with the reason.
  An **unnecessary `using`** (IDE0005) and a **broken XML doc comment** (a `cref` to nothing, a `paramref` to a
  parameter that does not exist) fail the build too – that is why `GenerateDocumentationFile` is on in
  `Directory.Build.props` (missing comments, CS1591/CS1573, are not required). Remove unused usings and sort the rest:
  `dotnet format style eShopMonolith.slnx --diagnostics IDE0005` (or *Remove and Sort Usings* in the IDE).

## Security headers

Every response carries a strict **Content Security Policy** (only scripts and styles from our own files, no inline
code; the card page alone may also use PayPal's script) and the usual browser protections (`nosniff`, `Referrer-Policy`, `X-Frame-Options`, `Permissions-Policy`,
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
one **migration bundle** and applies it before deploying the app – so a migration must keep the previous app version
working (expand/contract, [`docs/deployment.md`](docs/deployment.md#4-migrations-in-azure)). Never edit a migration
that is already on `main`. To start over locally:
`dotnet ef database drop -p src/eShopMonolith.Infrastructure -s src/eShopMonolith.Web`.

## MCP server – manage the shop from Claude

The web app is also a **remote MCP server** at `/mcp`: 20 tools (8 read-only, 12 that change something, among them setting a product's picture from an allowed
image host) that call the
same use cases as the admin pages. Off unless `Mcp:Enabled` is `true` (it is in Development and in
Azure). The only way in is **OAuth**: you sign in as admin with the second factor and approve the app; *Connected apps*
in the admin area shows and revokes connections. Keep every write tool on **"ask every time"** in the Claude app –
customer texts reach the model.

Quick start with Claude Code, while `dotnet run` is running:
```powershell
claude mcp add --transport http --scope user --client-id claude-code --callback-port 33418 eshop http://localhost:5214/mcp
```
Then `/mcp` → `eshop` → **Authenticate**. The tool list, the Claude app steps and how to add a tool:
[`docs/mcp-server.md`](docs/mcp-server.md).

## CI/CD and Azure

The code and the pull requests are on GitHub; the pipeline runs in Azure DevOps and reads the GitHub repository.

Work on a branch named `feature/`, `fix/`, `refactor/`, `ci/`, `docs/`, `chore/` or `test/` …; a push builds and tests
it (stage **Build**). Merge through a pull request when the branch's last run is green; the push to `main` builds again
and deploys to `rg-eshopmonolith` (stage **Deploy_Dev**: Bicep → migration bundle → app → smoke test). A change of
documentation alone skips both. Details and rollback: [`docs/deployment.md`](docs/deployment.md); resources,
costs (~0) and bootstrap: [`docs/azure-setup.md`](docs/azure-setup.md).

In Azure there are no keys or passwords: managed identity and Entra auth everywhere. The only secrets – the first
admin's e-mail and password – are in Key Vault.
