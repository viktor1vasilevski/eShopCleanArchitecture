# Phase 19 – A key for the readiness probe, and Bicep checked before the merge

Read [`docs/OVERVIEW.md`](../OVERVIEW.md), [`18-database-idle-cost.md`](18-database-idle-cost.md) and the analysis
[`docs/analysis/project-analysis-2026-11-15.md`](../analysis/project-analysis-2026-11-15.md) (findings S2 and I5) first.

## Goal
1. **Only the pipeline may ask `/health/ready`.** Today anyone on the internet can call it in a loop, and every call
   opens a database connection, so the serverless database stays awake and is billed. After this phase a call without
   the right key is a plain 404, and the database is never touched.
2. **Bicep errors show up on the branch, not after the merge.** Today `infra/main.bicep` is compiled for the first time
   in Deploy_Dev, after the merge to `main`. After this phase the Build stage compiles and lints it, so a red branch
   build stops the PR.

## Learning focus
A secret that exists only for one deployment, and is therefore never stored and never needs rotating. Moving the
infrastructure check to the left, onto the branch build.

## Today's state (2026-11-15)
- `/health/ready` (`HealthCheckExtensions`) is anonymous and has no rate limit. It runs `CanConnect` on SQL and a blob
  `Exists`.
- Its only real caller is the pipeline's smoke test. App Service's own health check uses `/health` (no database), and
  only on paid plans.
- The pipeline can deploy to the resource group but cannot read Key Vault secrets (by design, `azure-setup.md`).
- `az bicep lint --file infra/main.bicep` reports nothing today; `infra/main.dev.bicepparam` compiles.

## Decisions
| # | Question | Proposal | Why |
|---|---|---|---|
| F1 | What a caller must send | The header `X-Health-Key: <key>`. Without it, or with a wrong one, the answer is **404**: the endpoint does not exist for that caller. The key is compared in constant time, on hashes (as for the MCP key). | 404 tells a scanner nothing, not even that something is there. No health check runs, so the database is not touched. |
| F2 | Where the key comes from | **A new random key for every deployment.** The pipeline makes it in the Bicep step and marks it secret (masked in the log). It passes the key to Bicep as a `@secure()` parameter, Bicep sets it as the App Service setting `Health__ReadyKey`, and the smoke test sends it. It is never in the repo, Key Vault or the pipeline Library. | **Owner's choice (2026-11-15): this option.** Nobody has to create, store or rotate it, and the pipeline does not need to read Key Vault (it may not). A key that leaks from an old log is worthless after the next deploy. |
| F3 | Not configured (local, tests) | `Health:ReadyKey` not set → the endpoint is open, as today. In Azure, Bicep always sets it. | Local runs and the existing tests stay simple. Only Bicep-deployed environments are public. |
| F4 | `/health` (liveness) | Unchanged and open. | It opens no connection and has no cost. App Service on a paid plan pings it. |
| F5 | Bicep in the Build stage | A step after the restore runs `az bicep build` (`main.bicep`), `az bicep build-params` (`main.dev.bicepparam`) and `az bicep lint`. **Any warning fails the build**, the same rule as for C#. No Azure sign-in is needed. | A typo in Bicep is found on the branch, before the merge, and not halfway through a deployment to `main`. |

### Side effects of F2
- Each deploy changes one app setting, so the Bicep step restarts the running app. The app is restarted a minute later
  by its own deployment anyway, so nothing new.
- The what-if preview always shows that setting as changed. That is expected noise.

## Build
1. **Web**:
   - `HealthCheckOptions` → `ReadinessOptions` (`Health:ReadyKey`);
   - in `HealthCheckExtensions`, a small middleware or endpoint filter in front of `/health/ready` (F1, F3);
   - the constant-time comparison shared with the MCP handler, in one helper.
2. **Infra**: `@secure() param healthReadyKey string` and the app setting `Health__ReadyKey`.
3. **Pipeline**:
   - the Bicep step makes the key (`openssl rand -base64 32`), passes it as a parameter and sets
     `##vso[task.setvariable variable=healthReadyKey;issecret=true]`;
   - the what-if gets its own throw-away key;
   - the smoke test sends `X-Health-Key`;
   - the new Build step (F5).
4. **Docs**: README (CI/CD), `architecture.md` (health checks), `azure-setup.md` (how to call `/health/ready` by
   hand: read the setting in the portal), `OVERVIEW.md`, this file's Status.

## Tests
- Integration, with a key configured:
  - no header → 404;
  - a wrong key → 404;
  - the right key → 200;
  - a refused call opens **no** database connection (`DatabaseActivity` stays empty);
  - `/health` stays open.
- Without a key: open, as today (the existing tests).
- Unit: the key comparison.
- Pipeline: the first run on the branch must show the Bicep step green.

## Costs
None.

## Out of scope
The MCP keys (S1), Category `RowVersion` (D3), catalog caching (P1), the `AccountService` split (A1/C1).

## Status
Approved 2026-11-15 (F2: a new key per deployment). Built on branch `fix/protect-readiness-probe`, not committed yet.

- **Done**:
  - Web: `ReadinessOptions` (`Health:ReadyKey`, header `X-Health-Key`). In `HealthCheckExtensions`, `/health/ready`
    gets a key check in front of the checks; without the right key the answer is a bare 404 (no status page) and no
    check runs. `SecretComparer` is shared with the MCP key handler (moved out of it).
  - Infra:
    - `@secure() @minLength(32) param healthReadyKey` and the app setting `Health__ReadyKey`.
    - `main.dev.bicepparam` reads the key with `readEnvironmentVariable('HEALTH_READY_KEY')` and **no default**: without
      the variable the file does not compile. A deployment with an open probe is therefore impossible, and a default
      `''` was already refused at compile time by `@minLength`.
  - Pipeline:
    - new Build step "Check infrastructure", in which any error or warning fails;
    - the what-if gets a throw-away key;
    - the Bicep step makes the key (`openssl rand -base64 32`) and keeps it as a secret variable;
    - the smoke test sends it (a secret variable reaches a script only through `env`).
  - Docs: README, `architecture.md`, `azure-setup.md` (asking the probe by hand; a what-if by hand needs
    `$env:HEALTH_READY_KEY`), `ways-of-working.md`, `OVERVIEW.md`.
- **Tests**: integration `ReadinessKeyTests` (2):
  - without a key and with a wrong key, a bare 404 and **no** database connection (`DatabaseActivity` stays empty);
    with the right key, 200 and a connection;
  - `/health` stays open.

  The existing tests (no key configured) stay open as before. The planned unit test for the comparison is covered by
  these integration tests: the Web project has no unit-test project.
- **Proven locally**: the Build step's script passes on today's files and fails on a copy with an unused variable
  (`no-unused-vars` warning).
- **To prove in the pipeline**: the new Build step on the branch run (az CLI on the hosted agent), and after the merge
  the smoke test with the key.
