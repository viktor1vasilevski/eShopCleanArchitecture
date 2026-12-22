# Phase 38 – The code on GitHub, the pipeline in Azure DevOps

## Goal
The repository moved from Azure Repos to GitHub (`viktor1vasilevski/eShopCleanArchitecture`) with its whole
history. After this phase GitHub is the only place for code and pull requests, and the **same** Azure pipeline reads it
from there: same stages, same tests, same deployment to `rg-eshopmonolith`.

## Learning focus
- **Where the code lives and where it is built are two choices.** Azure Pipelines builds a GitHub repository through a
  service connection; the Azure sign-in of the deployment has nothing to do with the repository.
- **The same YAML behaves differently per host.** Azure Repos ignores `pr:`; on GitHub a missing `pr:` means "build
  every pull request".
- **Rules that a host enforces can be lost in a move**: branch policies are not part of git.

## Decisions
| # | Decision | Why |
|---|---|---|
| D1 | Keep Azure Pipelines, no GitHub Actions. | The pipeline works and is documented; only the source changes. |
| D2 | Change the source of the existing pipeline instead of creating a new one. | Run history and the permissions on the environment and the service connection stay. |
| D3 | `pr: none`. | The push of a branch is built already; without the line every PR would be built twice, with one free parallel job. |
| D4 | `main` without technical protection. *Changed on 2026-12-20, when the repository became public: `main` is protected – only through a PR, also for the owner; no force push, no deletion (`azure-setup.md`, step 9).* | "Only through a PR" was only a rule; a direct push would still have had to pass the tests before it deployed. *Protection is free for a public repository. No approvals (one developer) and no required status checks (a docs-only PR starts no run).* |
| D5 | Merge commits only, the source branch deleted by GitHub. | The same history as before the move. |
| D6 | A revert is made on a `fix/` branch, not with GitHub's *Revert* button. | The button's branch is called `revert-…`, which is not in `trigger.branches.include`, so nothing would build it. |
| D7 | The pipeline reads GitHub through an OAuth service connection, not through the Azure Pipelines GitHub App. | Created in one step in *Get sources*. Microsoft recommends the app, which has its own identity and can be limited to chosen repositories; OAuth acts as the owner. Enough for a project with one person. |

## Build
- `azure-pipelines.yml`: `pr: none`; `.github` instead of `.azuredevops` in `trigger.paths.exclude`.
- The PR template moves to `.github/`, where GitHub looks for it.
- Docs: `CLAUDE.md`, `README.md`, `OVERVIEW.md` (also the missing roadmap lines of Phases 36 and 37),
  `ways-of-working.md`, `deployment.md` (triggers, rollback), `azure-setup.md` (steps 7 and 8 replace the Azure Repos
  branch policies).

By hand, by the owner: authorize Azure DevOps on GitHub (OAuth) and change the pipeline's source, disable the old
repository once the first deployment from GitHub is green.

## Not in this phase
- Moving the old pull requests and their comments: they stay in Azure DevOps.
- Renaming the solution, the Azure resources or the local folder.

## Status
- [x] Plan approved (2026-12-20)
- [x] History moved: both branches have the same commits on the two servers; there were no tags
- [x] Merge settings on GitHub
- [x] GitHub connected with OAuth and the pipeline's source changed (by the owner)
- [x] YAML, PR template and docs changed
- [x] `main` protected on GitHub (2026-12-20, by the owner, after the repository became public)
- [x] The push of `ci/github-source` starts Build only (run 20261220.1)
- [x] Its PR starts no second run
- [x] The merge to `main` builds and deploys; the smoke test is green (run 20261220.2)
- [x] The old repository in Azure DevOps is disabled (not deleted) – checked 2026-12-22
