# Phase 26 – Documentation: correct, de-duplicated, decisions as ADRs

Read [`docs/OVERVIEW.md`](../OVERVIEW.md) and [`docs/ways-of-working.md`](../ways-of-working.md) first.

## Goal
An audit on 2026-11-18 compared every Markdown file with the code. The docs are detailed and nearly right, but:

1. **Ten small facts are wrong**: "16 tools" (there are 17), "`POST /mcp` without a key" (no key since Phase 25), "the
   outbox poll" (no polling since Phase 18), `E:\repos\…` paths that do not exist, missing folders in
   `architecture.md` §9, a smoke test described without `/` and `/mcp`.
2. **The same text lives in three or four places**: the pipeline (README, `ways-of-working.md`, `azure-setup.md`, the
   YAML header), the MCP server (README ~85 lines, `architecture.md` ~60 lines). One change means four edits, and they
   already drift apart.
3. **Things nobody wrote down**: how to roll back a deployment, how to add an MCP tool, every setting in one place, the
   decisions as records you can find without reading 25 phase plans, deleting a branch after its merge.

## Learning focus
Documentation as part of the architecture: one source per fact, decisions recorded as ADRs (context, decision,
consequences), and docs that are checked against the code instead of trusted.

## Decisions (owner, 2026-11-18)
| # | Question | Decision | Why |
|---|---|---|---|
| D1 | New files at the repository root (`CONTRIBUTING.md`, `CHANGELOG.md`) | **None.** Ways of working stay in `docs/ways-of-working.md`; no changelog – the roadmap in `OVERVIEW.md`, the phase plans and the PRs are the history. `docs/architecture.md` stays (it already covers the target content). | One developer plus an assistant; a second file would repeat the first. No releases or versions to log. A new root file would also trigger Build + Deploy (only `docs`, `README.md`, `CLAUDE.md` are excluded) and wake the serverless database. |
| D2 | Every change on its own branch | Before the first file changes: a new branch from an up-to-date `main`, named `<type>/<what>`, where the type is one of the prefixes in `trigger.branches.include` of `azure-pipelines.yml` (`feature/`, `fix/`, `refactor/`, `ci/`, `docs/`, `chore/`, `test/`). The assistant creates the branch; the owner still commits and pushes. Rule in `CLAUDE.md` and `ways-of-working.md`. | Any other prefix runs no pipeline, so the branch is never checked before the PR. The list lives in the YAML; a new prefix changes both files. |
| D3 | After a merge | **Delete the source branch** ("Delete source branch after merging" ticked on *Complete*). Merge type stays **Merge (no fast-forward)**. The owner deletes the 6 merged branches still on `origin`. | Old branches pile up and hide the open work. Merge commits keep each step of a phase visible, as before. |
| D4 | ADRs | `docs/adr/`: an index and **12 short ADRs** (30–40 lines: Status, Context, Decision, Consequences, Alternatives, Links). The details stay in the phase plans, the ADR links to them. | Decisions become findable by topic; little duplication. |
| D5 | Rollback | **Roll forward**: revert PR → push to `main` → normal deployment. Schema changes follow **expand/contract** (the previous app version must work with the new schema), because the migration bundle never goes back. **Point-in-time restore** of the database only for a disaster (lost or broken data). | The pipeline has one way in; a re-run of an old deployment would put old code on a new schema. |
| D6 | New docs | `docs/mcp-server.md`, `docs/deployment.md`, `docs/configuration.md`, `docs/troubleshooting.md`, `.azuredevops/pull_request_template.md` (+ `.azuredevops` in `paths.exclude`). README and `architecture.md` keep a short summary and link to them. | One source per fact. |
| D7 | `docs/analysis/` | **Deleted.** Its third pass (2026-11-18) was never committed and is gone from the working copy; the second pass stays in git history (commit `fa3f564`). The open findings are kept under *Follow-up work* below. The links in plans 18–25 stay as they are (history). | The phase plans and this list carry what is still open. |
| D8 | `azure-setup.md`, "delete `Mcp--ApiKey`" | Removed: the owner deleted both secrets. | A done one-time step is noise. |

## Build
1. **Facts** (the ten mismatches): README, `architecture.md`, `testing.md`, `ways-of-working.md`, `CLAUDE.md`, `OVERVIEW.md`.
2. **`CLAUDE.md`** (≤ 100 lines): commands, where new code goes, workflow before and after a change, D2, D3, migrations,
   what not to do – links instead of repeating.
3. **`docs/mcp-server.md`**: tools, security, connecting, connected apps, adding a tool. README and `architecture.md`
   shortened to a summary + link.
4. **`docs/deployment.md`**: pipeline, environment, topology, configuration and secrets, migrations, smoke test,
   rollback (D5). README's CI/CD part and `ways-of-working.md` link to it.
5. **`docs/ways-of-working.md`**: branches (D2), commits, pull requests (D3), Definition of Done (moved from
   `CLAUDE.md`).
6. **`.azuredevops/pull_request_template.md`** and `.azuredevops` in `paths.exclude` of `azure-pipelines.yml`.
7. **`docs/adr/`** (D4).
8. **README** shortened: a map of the docs; the details live in the files above.
9. **`docs/configuration.md`** and **`docs/troubleshooting.md`**.
10. Delete `docs/analysis/` (D7); `azure-setup.md` (D8).

## Done when
- Every fact in the changed docs was checked against the code (source named in this Status).
- Build with 0 warnings; all test projects green, integration tests twice (nothing in the code changes, but the
  pipeline file does).

## Out of scope
- Changing code to match a doc (none needed so far) and the findings below.
- Rewriting the phase plans 01–25 (they are history).

## Follow-up work (from the third analysis, 2026-11-18)
Not part of this phase; each needs its own plan.
- **High – OAuth consent can be approved with a GET link.** `AuthorizationController.Authorize` answers GET and POST
  with the same action and reads `decision` from either (`Controllers/AuthorizationController.cs:40-42`); the global
  anti-forgery filter covers only unsafe methods. A link `/connect/authorize?…&decision=approve` opened by a signed-in
  admin would create a read+write connection and replace the existing one. Fix: approve only on POST + test.
- Background: stop timed retries after the back-off cap and shorten `BackgroundWork:ActivityWindow` (sweeps and pooled
  connections stretch every visit by 5–13 billed minutes).
- Reliability: an e-mail is given up after ~14 minutes of failures with no way to re-send it.
- Migrations: an expand/contract rule (written in `deployment.md` by this phase; enforcing it is not).
- Still open from the second pass: Application fakes run LINQ in memory (integration tests for query-heavy services);
  validation only at the entrances; OAuth seeder updates on every run; a duplicated batched-delete loop; retry on a
  dirty change tracker; `/connect/*` not rate-limited; the admin 2FA filter not enforced by a test; the seed password
  stays in Key Vault; Data Protection keys; Bicep owns all app settings; `ubuntu-latest`; no output cache; an image
  lookup per request.

## Status
Approved 2026-11-18 (D1–D8). Built on branch `docs/documentation-overhaul`, not committed yet.

- **Done**:
  - Facts: README (17 tools, "without a token"), `architecture.md` (no outbox poll, §9 folders, "baskets and
    orders"), `testing.md` (signal + `CheckInterval` 100 ms), `ways-of-working.md` (smoke test), `CLAUDE.md` and
    `OVERVIEW.md` (`D:\repos\…`). Also the code comment in `DropParentlessClientSpansSampler` and the YAML header and
    smoke-test log ("token", not "key").
  - `CLAUDE.md` (84 lines): branch rule (D2), commands, where new code goes, workflow, migrations, DoD. The DoD stays
    in `CLAUDE.md` as well as in `ways-of-working.md`, because `CLAUDE.md` is what the assistant reads every session.
  - New: `mcp-server.md`, `deployment.md` (incl. rollback, D5), `configuration.md`, `troubleshooting.md`, `adr/`
    (index + 0001–0012), `.azuredevops/pull_request_template.md`; `.azuredevops` in `paths.exclude`.
  - `ways-of-working.md`: Branches (D2), Commits, Pull requests (D3), Definition of done.
  - README shortened from 277 to ~180 lines with a map of the docs; MCP and OAuth details moved out of README and
    `architecture.md` into `mcp-server.md`; `azure-setup.md` without the done API-key step (D8).
  - `docs/analysis/` removed with `git rm` (D7). Relative links checked: the only broken ones are the six links from
    plans 18–25 to it, kept as history.
  - Sources checked: `azure-pipelines.yml`, `infra/main.bicep`, `main.dev.bicepparam`, `Options/*.cs`,
    `Mcp/**`, `McpConventionTests`, `EShopWebApplicationFactory`, `RateLimitingExtensions`, `grant-sql-access.cs`.
- **Results**: Release build with 0 warnings; Architecture 26, Domain 108, Application 238 green; integration 208
  green, **twice**.
- **Owner**: commit and push the branch (it builds, because `azure-pipelines.yml` changed); PR → Complete with
  "Delete source branch"; delete the 6 merged branches on `origin`; optionally tick "Delete source branch after
  merging" as the default in the repository's settings.
