# CLAUDE.md

Instructions for Claude (and any AI assistant) working in this repository. Read this first, then
[`docs/OVERVIEW.md`](docs/OVERVIEW.md) and the current phase plan in [`docs/prompts/`](docs/prompts/).
[`docs/study-guide.md`](docs/study-guide.md) shows where each pattern lives in the code.

This project is the **plain-monolith** sibling of `D:\repos\eShopAzure` (a modular monolith). Same shop, same
features, same layers – but one `AppDbContext`, navigations between entities and one transaction per use case.
Decisions: [`docs/adr/`](docs/adr/) and "Decisions taken before Phase 1" in `docs/OVERVIEW.md`.

## Communication
- The owner writes in **Macedonian**. Answer in Macedonian (Cyrillic).
- Everything in the repository is in **English**: code, comments, commit messages, docs, UI texts.
- Explain the *why*. Keep answers short; lead with the result.
- When the owner says "only questions" / "no code changes", do not edit files until told otherwise.

## Hard rules
- **A new branch before the first file changes** – never work on `main`. From an up-to-date `main`:
  `git switch -c <type>/<what>`. The type must be a prefix from `trigger.branches.include` in `azure-pipelines.yml`
  (`feature/`, `fix/`, `refactor/`, `ci/`, `docs/`, `chore/`, `test/`) – any other name runs no pipeline.
- **Never commit or push** unless the owner asks. The owner commits, pushes, and merges the PR on GitHub
  (merge commit; GitHub **deletes the source branch**). `main` changes only through a PR – GitHub
  enforces it (branch protection).
- **No secrets, passwords or personal data** in the repo, logs or test fixtures. No default/fallback passwords.
- **Plan first**: each phase starts with a plan in `docs/prompts/NN-name.md`; code only after the owner approves it.
- **No EF Core or Dapper in Application** – data access through `IRepository<T>` / specific repositories and
  `IUnitOfWork` ([ADR 0003](docs/adr/0003-repositories-and-unit-of-work.md)).
- **Rich entities**: behaviour and invariants live in the entity (private setters, factories, intent-named
  methods). No aggregates, but an entity owns its child collections (e.g. `Order` adds its own lines).
- **Comments say why, briefly**: a `<summary>` only when it adds what the name does not; no phase numbers or history
  in code; long explanations go to `docs/` or an ADR, with a one-line pointer
  ([`ways-of-working.md`](docs/ways-of-working.md#comments-in-code)).
- **Never edit a migration that is on `main`** – add a new one. Schema changes are expand/contract
  ([`docs/deployment.md`](docs/deployment.md#4-migrations-in-azure)).
- Reuse from `D:\repos\eShopAzure` only views, CSS, layout and small helpers. Write Domain, Application and
  Infrastructure from scratch – do not port its modular patterns (contracts between modules, compensation, several
  contexts).
- Do not touch the owner's local databases or Azurite data. For a visual check use throw-away containers and
  remove them afterwards. Ask before a long preview run.
- Azure: say what a resource costs before it is created; resources only via Bicep + pipeline; app settings only in
  `infra/main.bicep`. A push to `main` deploys to `rg-eshopmonolith`, unless it changes only the documentation
  paths in the next point.
- A new file outside `docs/`, `README.md`, `CLAUDE.md`, `.github/` triggers Build (and on `main` a deployment,
  which wakes the serverless database) – keep documentation in those places.

## Commands
```powershell
dotnet build eShopMonolith.slnx                                # 0 warnings – warnings are errors
dotnet test tests/eShopMonolith.ArchitectureTests              # + Domain.Tests, Application.Tests (fast)
dotnet test tests/eShopMonolith.IntegrationTests               # Docker Desktop must run; run it twice
dotnet test tests/eShopMonolith.E2ETests                       # browser (Playwright); Docker; run it twice
dotnet tool restore                                            # dotnet-ef, reportgenerator, pinned in dotnet-tools.json
.\scripts\coverage.ps1                                         # coverage report of all tests (-UnitOnly: no Docker)
dotnet ef migrations add <Name> -p src/eShopMonolith.Infrastructure -s src/eShopMonolith.Web -o Migrations
.\scripts\refresh-packages.ps1                                 # after a package change: refresh all lock files
```
No separate format step: style rules from `.editorconfig` run in the build (`EnforceCodeStyleInBuild`).

## Where new code goes
| What | Where |
|---|---|
| Entity, value object, domain rule | `Domain/Entities`, `Domain/ValueObjects` (+ `Domain.Tests`) |
| Use case | interface in `Application/Interfaces`, `internal` service in `Application/Services`, request/response in `Requests/<Area>` / `Responses/<Area>`, validator in `Validations/<Area>` (the service calls it first; controllers and MCP tools never validate), errors in `Constants` (+ `Application.Tests` with fakes) |
| Persistence | EF mapping in `Infrastructure/Configurations`, a specific repository only when `Include` is needed, then a migration |
| Page | thin `sealed` controller in `Web/Controllers` or `Web/Areas/Admin/Controllers`; JS/CSS in `wwwroot` (no inline code – CSP) |
| MCP tool | `Web/Mcp/Tools` + the name in `McpConventionTests` ([`docs/mcp-server.md`](docs/mcp-server.md#6-add-a-new-tool)) |
| Setting | options class + [`docs/configuration.md`](docs/configuration.md) (+ Bicep if Azure needs it) |

## Workflow
1. **Before**: new branch (above); read the plan, the relevant part of [`docs/architecture.md`](docs/architecture.md)
   and the code itself – don't guess file names or APIs.
2. **While**: Domain → Application → Infrastructure → Web; tests at the right level ([`docs/testing.md`](docs/testing.md)).
3. **After every change**: build (0 warnings) and the fast tests; before handing over, all five test projects with the
   integration and browser tests twice.
4. **Hand over**: the Definition of Done below.

## Definition of done (for every change)
1. Builds with **0 warnings**; all test projects pass (integration and browser tests twice for flakiness).
2. New behaviour has tests at the right level.
3. Docs updated: README (if setup/commands changed), the affected doc in `docs/`, the phase plan's **Status**, an ADR
   if a decision changed.
4. A short summary for the owner in Macedonian: what changed, what is *not* done, what the owner must do.

Full ways of working (branches, commits, PRs): [`docs/ways-of-working.md`](docs/ways-of-working.md).

## Environment notes (Windows)
- Shells: PowerShell and Git Bash. Large heredocs with Razor (`@`, quotes) break in Bash – use the editor tool.
- `jq` and Python are not installed; use PowerShell or `az --query`.
- Docker Desktop must be started manually before integration tests.
- The owner runs Azurite from Visual Studio's bundled copy, not Docker.
- Code and PRs: GitHub, `viktor1vasilevski/eShopCleanArchitecture`, remote `origin`. Pipeline: Azure DevOps,
  org `viktorvasilevski2`, project `E`; it reads the GitHub repository.
- Permission changes in Azure are run by the owner in a separate PowerShell window (the `!` prefix does not work in
  the owner's client).
