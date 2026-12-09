# Phase 34 – Fewer, better comments

## Goal
About one line in five in `src` was a comment (Domain 23 %, Application 22 %, Infrastructure 19 %, Web 15 %). Most
said something useful, but three kinds slowed the reader down:
1. **History** – 109 references like "Phase 24" or "found by the owner" in `src`. Git, the phase plans and the ADRs
   already keep that; in code it ages.
2. **Long stories that repeat the docs** – blocks of 13–23 lines (`OutboxProcessor`, `BackgroundWorkService`,
   `HttpProductImageDownloader`, …) that say again what an ADR or `docs/*.md` says. Two or three copies of one truth
   drift apart.
3. **Summaries that restate the name.**

This phase writes the rule down and cuts the comments to it. **No behaviour changes.**

## The rule
In [`ways-of-working.md`](../ways-of-working.md#comments-in-code) and, short, in `CLAUDE.md`: why, not what; a
`<summary>` only when it adds something; no history; long explanations in `docs/` or an ADR with a one-line pointer;
type summaries about five lines at most.

## Decisions
| # | Question | Decision |
|---|---|---|
| C1 | Scope | All of `src` (C#). Files with five or more comment lines are read one by one; the rest only for phase numbers and summaries that restate the name. Razor views and JavaScript have few comments: only phase numbers. |
| C2 | Tests | Lighter: phase numbers out; "Regression: …" notes stay (they say why the test exists); the test name is the story. |
| C3 | What stays | The *why* of non-obvious code (ordering, concurrency, security choices), public contracts' summaries (Application interfaces, options), and pointers to ADRs/docs. |
| C4 | Where long text goes | If a comment held the only copy of an explanation, it moves to the matching doc before it leaves the code. |
| C5 | Proof | A script checks that the diff touches **only comment lines** (and blank lines): no code changed. Then build, all tests. |

## Status
Approved 2026-12-09 by the owner ("everything: cleanup, plan and rule"). Branch `refactor/comment-diet`.

Done:
- The rule: `ways-of-working.md` (Comments in code) and one line in `CLAUDE.md`.
- `src`: comment lines 2,486 → 1,604 (−35 %): Domain 314 → 245, Application 858 → 538, Infrastructure 671 → 415,
  Web 643 → 406. Share of comment lines: Domain 19 %, Application 15 %, Infrastructure 12 %, Web 10 %.
- Phase numbers: 109 in `src` and 44 in `tests` → 0 in comments. One stays in a **log message** of `McpLog`
  (code, not a comment – out of scope by C5).
- C4: every removed explanation was checked against the docs (outbox, background work, SequentialGuid, row locks,
  downloads, OAuth, sampler, cookies); each one is already in `architecture.md`, `mcp-server.md` or an ADR.
- Two stale comments fixed on the way: the MCP rate limit spoke of an "API key" (it is an OAuth token now), and an
  `ICurrentUser` note got the registration order right.
- C5 proof: in `git diff main`, 2,617 changed lines in 215 files – **none** outside a `//` comment or a blank line.
- Build 0 warnings. Tests: Architecture 29, Domain 110, Application 304 – passed.
