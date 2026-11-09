# CLAUDE.md

Instructions for Claude (and any AI assistant) working in this repository. Read this first, then
[`docs/OVERVIEW.md`](docs/OVERVIEW.md) and the current phase plan in [`docs/prompts/`](docs/prompts/).

This project is the **plain-monolith** sibling of `E:\repos\eShopAzure` (a modular monolith). Same shop, same
features, same layers – but one `AppDbContext`, navigations between entities and one transaction per use case.
All design decisions taken so far are in `docs/OVERVIEW.md` ("Decisions taken before Phase 1").

## Communication
- The owner writes in **Macedonian**. Answer in Macedonian (Cyrillic).
- Everything in the repository is in **English**: code, comments, commit messages, docs, UI texts.
- Explain the *why*. Keep answers short; lead with the result.
- When the owner says "only questions" / "no code changes", do not edit files until told otherwise.

## Hard rules
- **Never commit or push** unless the owner asks. The owner commits and pushes.
- **No secrets, passwords or personal data** in the repo, logs or test fixtures. No default/fallback passwords.
- **Plan first**: each phase starts with a plan in `docs/prompts/NN-name.md`; code only after the owner approves it.
- **No EF Core or Dapper in Application** – data access through `IRepository<T>` / specific repositories and
  `IUnitOfWork` (decision 1 in `OVERVIEW.md`).
- **Rich entities**: behaviour and invariants live in the entity (private setters, factories, intent-named
  methods). No aggregates, but an entity owns its child collections (e.g. `Order` adds its own lines).
- Reuse from `E:\repos\eShopAzure` only views, CSS, layout and small helpers (decision 6). Write Domain,
  Application and Infrastructure from scratch – do not port its modular patterns (contracts between modules,
  compensation, several contexts).
- Do not touch the owner's local databases or Azurite data. For a visual check use throw-away containers and
  remove them afterwards. Ask before a long preview run.
- Azure (dev, since Phase 8 – `docs/azure-setup.md`): say what a resource costs before it is created; resources only
  via Bicep + pipeline. Every push to `main` deploys to `rg-eshopmonolith`.

## Definition of done (for every change)
1. Builds with **0 warnings**; all test projects pass (run the integration tests twice for flakiness).
2. New behaviour has tests at the right level.
3. Docs updated: README (if setup/commands changed) and the phase plan's **Status** section.
4. A short summary for the owner in Macedonian: what changed, what is *not* done, what the owner must do.

## Environment notes (Windows)
- Shells: PowerShell and Git Bash. Large heredocs with Razor (`@`, quotes) break in Bash – use the editor tool.
- `jq` and Python are not installed; use PowerShell or `az --query`.
- Docker Desktop must be started manually before integration tests.
- The owner runs Azurite from Visual Studio's bundled copy, not Docker.
- Azure DevOps: org `viktorvasilevski2`, project `E`. Permission changes in Azure are run by the owner in a
  separate PowerShell window (the `!` prefix does not work in the owner's client).
