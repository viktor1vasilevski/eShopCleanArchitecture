# Ways of working

How the owner and the AI assistant work on eShopMonolith. The project is for **learning and comparison**
(plain vs modular monolith), so understanding matters as much as working code.

## 1. Phases
- The work is split into phases (see the roadmap in [`OVERVIEW.md`](OVERVIEW.md)). One phase at a time.
- Each phase starts with a **plan** in `docs/prompts/NN-name.md`:
  goal, learning focus, decisions (table with *why*), build steps, out of scope, done when.
- The owner reviews the plan. **No code before approval.** Open questions are decided before coding,
  with a recommendation and its trade-offs.
- During the phase, decisions that differ from the plan are recorded in the plan's **Status** section.
- At the end: a summary of what was built, how it differs from eShopAzure, and what comes next.

## 2. Roles
| Who | Does |
|---|---|
| Owner | Decides scope and trade-offs, reviews plans and code, tests locally, **commits and pushes**, runs anything that changes permissions in Azure. |
| Assistant | Writes plans, code, tests and docs; runs builds and tests; explains. Never commits or pushes unless asked. |

## 3. A typical change
1. Read the relevant code first (don't guess file names or APIs).
2. Implement in layers: Domain → Application → Infrastructure → Web (see [`architecture.md`](architecture.md)).
3. Add tests at the right level (see [`testing.md`](testing.md)).
4. `dotnet build` (0 warnings – enforced, warnings are errors) and all tests green; integration and browser tests twice.
5. Update docs (README, the phase's Status).
6. Hand over: summary, what the owner should try, what is not done.
7. Owner tests locally → commits → pushes → the pipeline runs (section 4).

Step 0 is always a new branch (section 4, Branches).

## 4. Git and CI
The code is on GitHub: `viktor1vasilevski/eShopCleanArchitecture` (the solution is still called
eShopMonolith). The pipeline runs in Azure DevOps (org `viktorvasilevski2`, project `E`) and reads the GitHub repository.

Default branch: `main`. It changes **only through a pull request**, and GitHub enforces it (branch protection, set up in
[`azure-setup.md`](azure-setup.md#one-time-bootstrap-done-2026-11-09), step 9):
- A direct push to `main` is refused, for the owner too (*Do not allow bypassing the above settings*).
- A force push to `main` and deleting it are refused.
- No approval is required: there is one developer, and an author cannot approve their own PR.
- The status check `eShopMonolith` (the pipeline's run) is required: a PR can be merged only when the last run of its
  branch is green. A branch whose name has no known prefix runs nothing, so its PR stays blocked.

### Branches
- **Every change starts on a new branch** from an up-to-date `main` – never on `main` itself, also for one line of docs.
  The assistant creates it (`git switch -c <type>/<what>`) before the first file changes; the owner commits and pushes.
- Name: `type/what-it-changes` – lower case, English, 2–4 words joined with `-`. The name says *what* changes, not which
  phase (that is in the plan). Example: `fix/sql-sequential-ids`.
- **The type must be one of the prefixes in `trigger.branches.include` of `azure-pipelines.yml`**: `feature/` (new
  behaviour), `fix/` (wrong behaviour), `refactor/` (structure only), `ci/` (pipeline, Bicep), `docs/`, `chore/`
  (packages, configuration), `test/`. A branch with any other name runs no pipeline, so it is never built or tested
  before its PR. A new type means changing the YAML and this list together.

### Commits
Made by the owner. English, imperative, one line that says what changes ("Add catalog entities and admin pages"); a
body only when the *why* is not obvious. The type is already in the branch name, so no `feat:` prefixes.

### Pull requests
1. Push the branch → its run must be **green**. A PR starts no run of its own (`pr: none`), so the
   branch's last run is the check.
2. Create the PR to `main` on GitHub; the template
   ([`.github/pull_request_template.md`](../.github/pull_request_template.md)) holds the checklist.
3. **Merge pull request** – always a merge commit (squash and rebase are switched off). GitHub deletes the source branch;
   delete the local one with `git branch -d <name>`. There is no approval step: an author cannot approve their own PR
   on GitHub.
4. The push to `main` builds again and deploys (`Deploy_Dev`). Merge pull requests that are ready **one after the other**: a
   deployment wakes the free database, and the next one soon after finds it awake.

Pipeline, deployment and rollback: [`deployment.md`](deployment.md). The organisation has **1** free Microsoft-hosted
parallel job (1,800 min/month); do not buy parallel jobs.

### Package updates
On the first day of a month Dependabot ([`.github/dependabot.yml`](../.github/dependabot.yml)) opens pull requests with newer
packages: one for all minor and patch updates, one for each major update. A security update can come on any day. Nothing is
merged by itself.

The PR is usually **red at first**: Dependabot does not refresh every lock file, and the pipeline restores exactly what they say.
1. Look at the versions in the PR. For a major update read its release notes. Not wanted → close the PR.
2. `git fetch`, then `git switch <branch of the PR>` (`chore/nuget/…`).
3. `.\scripts\refresh-packages.ps1` – refreshes the lock files of the solution and of `scripts/grant-sql-access.cs`.
4. If the PR updates EF Core, two versions follow it by hand, because Dependabot does not change them:
   - `dotnet-ef` in `dotnet-tools.json`: the same version as EF Core.
   - `Microsoft.Data.SqlClient` in `Directory.Packages.props`: the version that
     `src/eShopMonolith.Infrastructure/packages.lock.json` now shows. Then step 3 again.
5. Build and test as for every change, commit, push. Green → merge; the merge deploys.

After your push Dependabot no longer updates that branch. If `main` has changed the same files meanwhile, merge `main` into it
and do step 3 again.

### Definition of done (every change)
1. Builds with **0 warnings** (enforced: warnings are errors); all test projects pass, integration and browser tests **twice**.
2. New behaviour has tests at the right level ([`testing.md`](testing.md)).
3. Docs updated: README if setup or commands changed, the affected doc in `docs/`, the phase plan's **Status**, and an
   ADR when an architectural decision changed.
4. A short summary for the owner in Macedonian: what changed, what is *not* done, what the owner must do.

### Comments in code
A comment earns its place by saying something the code cannot. Phase 34 cut the comments to this rule.
- **Why, not what.** Explain a reason, a trade-off, a trap (*"send first, save after: at-least-once"*). Never narrate
  what the next line does.
- **A `<summary>` only when it adds something the name does not**: a rule, an order, when it fails, a unit, who calls
  it. `/// <summary>Registers the application services.</summary>` over `AddApplication` goes.
- **No history**: no phase numbers, *"found by the owner"*, *"before X it was Y"*. History lives in the commit, the
  phase plan (`docs/prompts/`) and the ADRs. A test may say which bug it guards against (*"Regression: …"*) – that is
  why the test exists – but without the phase number.
- **One source of truth.** A long explanation belongs in `docs/` or an ADR; the code points to it in one line
  (*"see ADR 0015"*). The same list of rules in a comment, an ADR and a doc drifts apart.
- **Short**: a type's `<summary>` about five lines at most; a member's one or two.
- Public contracts (interfaces in Application, options classes) keep their summaries: they are read where they are
  used, through IntelliSense.

## 5. Reuse from eShopAzure (decision 6)
- **Copy and adapt**: views, CSS, layouts, the admin menu, small helpers (`Result`/`Error`, `DomainException`,
  `TempDataKeys`, `ModelStateExtensions`, the test factory and HTTP helpers).
- **Write from scratch**: Domain, Application, Infrastructure. Do not port modular patterns (cross-module contracts,
  compensation, several contexts) – the difference is the point of the project.

## 6. Security and privacy rules
- No secrets, passwords or personal data in the repository – including tests and docs.
  Tests generate random passwords; local secrets live in **User Secrets**.
- No default or fallback passwords. The admin is seeded only from configuration, only if no admin exists.
- Registration can never create an admin.
- Every unsafe HTTP method carries an anti-forgery token (global filter). Redirects use `Url.IsLocalUrl`.
- Login is rate limited.
- Do not touch the owner's local databases or Azurite data; use throw-away containers for checks.

## 7. Communication
- The owner writes in Macedonian; answers are in Macedonian. Repository content is in English.
- Lead with the result; then the details that matter. Tables for comparisons, short lists for steps.
- Be honest about what was **not** verified (e.g. "not checked visually").
- When something fails, show the real error and the cause before fixing it.
