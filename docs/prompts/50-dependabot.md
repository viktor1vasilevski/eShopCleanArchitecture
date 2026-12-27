# Phase 50 – Dependabot

## Goal
Today nobody says that a package is old. NuGet Audit stops the build when a package has a known vulnerability, but a year of
ordinary updates can be missed, and then they all come at once. After this phase, once a month, GitHub opens a pull request:
"these packages have a newer version". The owner looks, lets the tests run, and merges – or not.

## What was found
- **Dependabot cannot finish the job in this repository.** With central versions, lock files and project references it does not
  refresh every `packages.lock.json` ([dependabot-core#13950](https://github.com/dependabot/dependabot-core/issues/13950), open).
  The pipeline restores with `--locked-mode`, so such a PR is **red until a person refreshes the lock files**. That is the safe
  way to fail: nothing half-updated can be merged.
- **It does not know `scripts/grant-sql-access.cs`** ([#15187](https://github.com/dependabot/dependabot-core/pull/15187), open) **or
  a `dotnet-tools.json` in the root** ([#7969](https://github.com/dependabot/dependabot-core/issues/7969), open).
- **A gap of ours**: the lock file of that script is checked only while deploying. Tried in a copy: raise
  `System.Security.Cryptography.Pkcs`, refresh only the solution, and the script's restore fails with NU1004. The build would be
  green, and the deployment would stop after the migrations and before the new app.
- **No new pipeline trigger is needed**: Dependabot can name its branches `chore/…`, which the pipeline already builds.

## Learning focus
- **A tool that proposes, a person who decides.** Every merge deploys, so nothing is merged by itself.
- **Not the newest at once**: a stolen package is usually found within days. Waiting a week costs nothing.
- **A check belongs before the merge**, not in the deployment.

## Decisions
| # | Decision | Why |
|---|---|---|
| D1 | Dependabot, once a month, waiting 7 days after a release (`cooldown`). | Built into GitHub. The wait does not apply to security updates. |
| D2 | Minor and patch updates in **one** PR; each major one alone; at most 5 open. | Each push costs a run of about 10 minutes, each merge a deployment. A major update has to be read. |
| D3 | No major updates of `Microsoft.AspNetCore.*`, `Microsoft.EntityFrameworkCore.*`, `Microsoft.Extensions.*`, `Microsoft.Bcl.*`, `System.*` and the SDK. | They belong to .NET 11. The shop stays on .NET 10; changing that is a phase, not a PR. |
| D4 | `Microsoft.Data.SqlClient` is left out. | Only the script uses it directly, in the version EF Core brings to the app. |
| D5 | Branches named `chore/…` (`pull-request-branch-name.prefix`). | The same rule for a person and a program. The trigger list stays as it is. |
| D6 | **`scripts/refresh-packages.ps1`** refreshes the lock files of the solution and of the script. The owner runs it on the PR's branch, tests, commits and pushes. | One command instead of two, of which the second is easily forgotten. |
| D7 | The Build stage also restores the script, locked. | Closes the gap above, also for updates made by hand. |
| D8 | *Dependabot security updates* **on** (a GitHub setting). | It was off only because its branches were not built. |

**Not chosen – Renovate**: it refreshes the lock files of the projects itself and knows `dotnet-tools.json`. But it is a program
of another company with write access to the repository, and the script's lock file would still be ours to refresh. A pipeline
that pushes the refreshed files would need write access too.

## Build
1. `.github/dependabot.yml`: `nuget` and `dotnet-sdk` (D1–D5), checked against GitHub's published schema.
2. `scripts/refresh-packages.ps1` (D6), tried with a real update in a temporary copy.
3. `azure-pipelines.yml`: the locked restore of the script, next to the solution's (D7); seen failing on a stale file.
4. Docs: `ways-of-working.md` (what to do with such a PR), `README.md`, `azure-setup.md` (D8), `deployment.md`,
   `troubleshooting.md`, `OVERVIEW.md`.

The packages themselves are **not** updated here; the first PR does that. No Azure resource, no cost. The merge deploys, because
`azure-pipelines.yml` changes. Dependabot starts working as soon as its file is on `main`.

## Not in this phase
- `dotnet-ef` and `reportgenerator` (`dotnet-tools.json`), the versions of pipeline tasks and of the Bicep API: still by hand.
- Merging by itself.

## Status
- [x] Approved by the owner (2026-12-24)
- [x] Built (branch `chore/dependabot`)
  - [x] Steps 1–4. In a temporary copy with newer packages: with only the solution refreshed, the locked restore of the script
    failed (NU1004); after `refresh-packages.ps1` both passed. The build and the fast tests pass
  - [x] Integration and browser tests passed, twice
  - Found: the script uses `Microsoft.Data.SqlClient` 6.1.7, but EF Core already brings 6.1.8 to the app. Left for the first
    PR, because this phase updates no packages
- [x] Merged (PR #30) and deployed on 2026-12-24; *security updates* are on
- [x] The first PRs of Dependabot merged (#31–#34, 2026-12-24). `Microsoft.Data.SqlClient` followed EF Core to 6.1.8 afterwards
  (branch `chore/sqlclient-and-phase-50-status`)
