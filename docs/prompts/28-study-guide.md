# Phase 28 – A study guide: how to read this project

Read [`docs/OVERVIEW.md`](../OVERVIEW.md), [`docs/architecture.md`](../architecture.md) and
[`26-documentation.md`](26-documentation.md) (one source per fact) first.

## Goal
**Someone who opens the project in a year, the owner included, knows where to start and in what order to read.**
Today the docs are rich (about 1,500 lines, 12 ADRs, 27 phase plans), but they are organised by *topic*
(`architecture.md`) and by *history* (`prompts/`), not by *learning*. After this phase one page, `docs/study-guide.md`,
leads through the code in tours. Each tour follows one idea through the real files.

## Learning focus
The project as a textbook: every important pattern has an entry point, a path through the code, the test that proves
it and a small exercise that shows why it is there.

## Today's state (2026-11-26)
- `README.md` → "Documentation" lists the docs; `OVERVIEW.md` explains why the project exists and the roadmap.
- `architecture.md` explains every part, but expects the reader to know where to look in the code.
- Nothing says "read this first, then this".

## Decisions
| # | Question | Proposal | Why |
|---|---|---|---|
| G1 | Shape of a tour | **Why** (2–3 sentences) → **stops**: files and types in reading order, one line each on what to notice → **the proof**: the test(s) → **try it**: one small exercise (e.g. "remove the row version from `Product` and run test X – see two checkouts both win"). | Reading alone is passive; breaking it on purpose and watching a test fail is how the pattern sticks. |
| G2 | Which tours, in which order | 1 A request end to end (checkout) · 2 Rich entities and value objects · 3 Errors: `Result`, domain exceptions, validation · 4 Data access: repositories, unit of work, EF mapping, migrations · 5 Concurrency: row versions · 6 Outbox and background work · 7 Identity and security (2FA, CSP, rate limits) · 8 MCP and OAuth · 9 Observability · 10 Tests: the pyramid and architecture tests · 11 Azure: Bicep, pipeline, managed identity, cost. | From the code you meet first to the things around it; each tour needs only the ones before it. |
| G3 | Duplication | The guide **links** to `architecture.md` and the ADRs for explanations; it adds only the reading order, what to notice and the exercises. Files and types by name, **no line numbers**. | One source per fact (Phase 26). Line numbers rot with every change; type names are found with one search. |
| G4 | Keeping it true | A small architecture test: every `src/…` or `tests/…` path named in `docs/**/*.md` must exist. | A study guide with dead paths is worse than none. Caveat: it is a new file under `tests/`, so this PR runs the Build (no deployment until merged; then a normal deployment). Without it, the phase is docs-only and runs nothing. |

## Build
1. `docs/study-guide.md` with the tours (G1–G3), each checked against the code; every exercise tried once to make sure
   the named test really fails.
2. Links: `README.md` "Documentation" (first entry), `OVERVIEW.md` (top + roadmap), `CLAUDE.md` (read-first list).
3. G4, if chosen: `DocumentationLinkTests` in `tests/eShopMonolith.ArchitectureTests`; fix any dead path it finds.
4. This file's Status.

## Tests
G4's test (if chosen); build with 0 warnings and the fast tests. No production code changes, so the integration tests
are not needed.

## Status
Approved 2026-11-26 with the proposed choices (G1–G4). Built on branch `docs/study-guide`, not committed yet.
- `docs/study-guide.md`: 11 tours. Every exercise was tried: the named test fails with the change and passes without it.
- One planned exercise was replaced: removing `.IsRowVersion()` (or only its concurrency check) changes the model, so
  every integration test stops at start-up with `PendingModelChangesWarning` instead of showing the conflict. Tour 5
  removes the token check in `ProductService.UpdateAsync` instead, and mentions the start-up failure as a lesson.
- `DocumentationPathTests` (Architecture tests): links and `src/` / `tests/` / `infra/` / `scripts/` paths in
  `README.md`, `CLAUDE.md` and `docs/` (not `docs/prompts/`). It found no dead path in the existing docs; checked that
  it fails for a dead link and a dead path.
- Links: `README.md` (first entry), `OVERVIEW.md` (top + roadmap), `CLAUDE.md`, `architecture.md` §8.
