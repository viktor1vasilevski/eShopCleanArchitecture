# Phase 31 – Code coverage as a report

Read [`docs/testing.md`](../testing.md) and the test steps of `azure-pipelines.yml` first.

## Goal
**Every pipeline run shows which lines of the shop no test runs**, as a browsable report: by project, by class, line by
line. A report to look at, not a number to chase.

Today nobody knows where the gaps are. `coverlet.collector` is referenced by four test projects but never switched on.
After this phase the pipeline has a *Code Coverage* tab, and the same report can be made locally with one command.

## Learning focus
**What coverage can tell, and what it cannot.**
- It shows code that **no** test runs: such code is certainly untested. That is the useful part.
- It cannot show whether a test **checks** anything: a test without an assert covers lines too. 100 % says little;
  0 % on a class says a lot.
- A **threshold** that fails the build tends to produce tests written for the number. That is why this phase has
  none (decision C2).
- **Line vs branch coverage**: `if (a && b)` is one line but four outcomes. The report shows both.

## Today's state (2026-12-09)
- `coverlet.collector` 6.0.4 in Architecture, Domain, Application and Integration tests; not in E2E. Never used:
  no `--collect`, no report.
- The pipeline runs unit, integration and browser tests as separate steps and publishes their results, without
  coverage.
- `.gitignore` already ignores coverlet's output files.

## Decisions
| # | Question | Proposal | Why |
|---|---|---|---|
| C1 | What is measured | The **four app assemblies** (Domain, Application, Infrastructure, Web), by **all** test levels together: one combined report. The tests themselves and TestSupport are not measured. | The question is "which shop code does no test reach", whichever level reaches it. The browser and integration tests run the app in the same process, so their coverage counts too. |
| C2 | Threshold | **None.** Report only. | A required number brings tests written for the number. The report is for finding gaps, not for passing a gate. A threshold can come later, once the real number is known. |
| C3 | What is left out | **Migrations** (generated), compiler-generated code and the **Razor views'** generated classes. | They are not code we write: counting them would make the number lie in both directions. |
| C4 | Settings in one place | A `coverage.runsettings` at the root, used locally and in the pipeline. | The same report on both sides; the exclusions are written once, with the reasons. |
| C5 | Pipeline | Each test step collects (`--collect "XPlat Code Coverage"`). One `PublishCodeCoverageResults@2` step merges them into the *Code Coverage* tab of the run. | The task merges the files itself and renders HTML; no extra tool on the agent. |
| C6 | Locally | **ReportGenerator** as a dotnet tool (pinned in `dotnet-tools.json`, like `dotnet-ef`), plus a short script `scripts/coverage.ps1` that runs the tests and opens `coverage-report/index.html`. The folder is git-ignored. | One command to see the same report at home. A pinned tool means everyone gets the same version. |
| C7 | E2E project | Gets `coverlet.collector` too. | Its four tests run real JavaScript paths through the server; they count. |

## Build
1. `coverage.runsettings` (C1, C3, C4).
2. `coverlet.collector` in the E2E project; lock files refreshed.
3. Pipeline: `--collect` and `--settings` in the three test steps; the publish step.
4. ReportGenerator in `dotnet-tools.json`; `scripts/coverage.ps1`; `coverage-report/` in `.gitignore`.
5. Run it once locally and write the **first numbers** into this file's Status: per assembly, plus the three classes
   with the largest gap. That is the starting point, and maybe a list for a later phase.
6. Docs: `testing.md` (a "Coverage" section: how to run it, how to read it, what it does not tell), README and
   `CLAUDE.md` commands, `OVERVIEW.md` roadmap, this file's Status.

## Tests
No new tests: this phase measures them. Check: the pipeline run shows the *Code Coverage* tab with the four assemblies
and without Migrations or views; the local script makes the same report. Build with 0 warnings; all five test projects
green (integration and browser twice).

## Not in this phase
- A threshold or a rule for new code ("diff coverage").
- Mutation testing (Stryker): it checks whether tests **detect** a change. That is the honest answer to "does my test
  assert anything", but much slower. A good later phase.
- Coverage of the JavaScript files.

## Status
Approved 2026-12-09 with the proposed choices C1–C7. Built on branch `ci/code-coverage`, not committed yet.
- **coverlet.collector 6.0.4 → 10.1.1.** 6.x could not instrument Application, Infrastructure and Web: it did not
  resolve .NET 10's shared-framework assemblies (`Microsoft.Extensions.Logging.Abstractions`), so only Domain was
  measured, silently. Found in coverlet's diagnostic log (`dotnet test … --diag diag.log`).
- The logging source generator's file (`obj/…/LoggerMessage.g.cs`) slips past coverlet's file exclusion; the local
  script drops it in ReportGenerator (`-filefilters`). In the pipeline's tab it stays: one small, fully covered entry.
- `-filefilters:-*obj*` would also have dropped `Domain/ValueObjects` – the filter names `\obj\` and `/obj/` exactly.

**First numbers** (all five test projects, 2026-12-09): lines **89.5 %**, branches **72.5 %**, methods 91 %.

| Assembly | Lines |
|---|---|
| Application | 96.2 % |
| Domain | 90.6 % |
| Infrastructure | 92.0 % |
| Web | 81.3 % |

The largest gaps worth a test (candidates for a later phase):
1. **Editing a discount** – `Admin/DiscountsController` 33 %, `DiscountRepository.GetForEditAsync` never runs: only
   creating a discount is tested.
2. **Changing the basket** – `BasketController.Update` and `Remove` never run.
3. **MCP tools** `ListCustomers` and the three review tools never run; `Admin/OrdersController` 54 %.

Expected gaps, no test needed: `AcsEmailSender` (only in Azure), `DesignTimeDbContextFactory` (only for `dotnet ef`).
