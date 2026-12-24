# Deployment

How code gets from a branch to Azure, and how to get back when it goes wrong. The pipeline is
[`azure-pipelines.yml`](../azure-pipelines.yml); the infrastructure is [`infra/main.bicep`](../infra/main.bicep). The
one-time bootstrap, the resources and their costs are in [`azure-setup.md`](azure-setup.md). Decision record:
[ADR 0011](adr/0011-azure-free-tier-managed-identity.md).

## 1. Pipeline
### When it runs
| Push to | Runs |
|---|---|
| `main` | Changes, Build, then Deploy_Dev |
| a branch starting with `feature/`, `fix/`, `refactor/`, `ci/`, `docs/`, `chore/` or `test/` | Changes, then Build |
| any other branch | nothing |
| `main` or a branch with such a name, with only `docs/`, `README.md`, `CLAUDE.md` or `.github/` changed | Changes only (a deployment would wake the serverless database for nothing) |

The code is on GitHub; the pipeline runs in Azure DevOps and reads it from there (`azure-setup.md`, step 7). A pull
request starts no run of its own (`pr: none`), because the push of its branch was already built. So **merge a PR only
when its branch's last run is green**; the push to `main` builds and tests again before it deploys.

The organisation has **one** free Microsoft-hosted parallel job (1,800 min/month). Agents: `ubuntu-latest`, which
ship with Docker (for Testcontainers) and the Azure CLI.

### Stage `Changes`
1. The source branch goes into the run name and a tag.
2. *Only documentation?* compares a branch with where it left `main` (all of it, not only the last push), and a merge on
   `main` with `main` before it. If only documentation changed, the other stages are skipped and the run is green, so
   GitHub gets a result for every PR. A run started by hand always does everything.

What it does not check: a `src/…` or `tests/…` path in the docs that does not exist. `DocumentationPathTests` finds that,
in the next run that builds.

### Stage `Build`
1. .NET SDK exactly as in `global.json`.
2. `dotnet restore … --locked-mode` of the solution and of `scripts/grant-sql-access.cs` – fails if a lock file is out of
   date. The script runs only in the deployment, after the migrations; checked here, its lock file cannot stop that half-way.
3. `dotnet build -c Release` – warnings are errors.
4. Bicep build + lint of `infra/main.bicep` and `infra/main.dev.bicepparam` – any warning fails (with a throw-away
   readiness key).
5. Unit tests (Architecture, Domain, Application) → test run *Unit tests*.
6. Integration tests (Testcontainers SQL Server + Azurite) → test run *Integration tests*.
7. `dotnet publish` of the web app → artifact `web`.
8. `dotnet ef migrations bundle` (self-contained, `linux-x64`) → artifact `migrations`.

### Stage `Deploy_Dev` (push to `main` only, after a green Build)
Environment `eshopmonolith-dev` with an **Exclusive lock**: one deployment at a time; a second quick push waits.
1. **What-if** of the Bicep deployment – a preview in the log, not blocking.
2. **Bicep** deployment to `rg-eshopmonolith`. It makes a new random readiness key (`Health__ReadyKey`) for this
   deployment, masked in every log and stored nowhere else. The address for the failure alert comes from the secret
   variable `alertEmail`; without it the step fails before it changes anything.
3. **Migrations**: the bundle runs against Azure SQL with the service connection's Entra sign-in (no password).
4. **SQL access**: `dotnet run scripts/grant-sql-access.cs` creates the app identity's database user (idempotent).
5. **Web app**: `AzureWebApp@1`, Linux, `DOTNETCORE|10.0`.
6. **Smoke test**: `/health/ready` with `X-Health-Key` until 200 (20 × 15 s – a paused database and a cold F1 app
   need time), then `GET /` → 200, `POST /mcp` without a token → 401 (MCP on) or 404 (off), and `POST /webhooks/paypal`
   without a signature → 400 (PayPal's messages on) or 404 (off).

## 2. Environment and topology
One environment, `dev`, in resource group `rg-eshopmonolith`. No staging slot (F1 has none).

```
Browser / Claude / PayPal's messages ──HTTPS──► App Service F1 (Linux, app-eshopmonolith-dev-…)
                              │ user-assigned managed identity id-eshopmonolith-dev (no keys anywhere)
                              ├──► Azure SQL serverless, free offer (sql-…, Germany West Central) – Entra-only
                              ├──► Storage account, container product-images – shared keys off; a lifecycle rule
                              │    deletes unsaved form images (temp/) after a day
                              ├──► Key Vault (RBAC) – the seed admin's e-mail and password, PayPal's sandbox keys
                              ├──► PayPal's sandbox (outside Azure) – with those keys; without them no online payment
                              ├──► Communication Services + Email (Azure-managed domain) – order and account e-mails
                              ├──► Application Insights → Log Analytics (daily cap 0.1 GB)
                              └──► Azure OpenAI (keys off) – text-embedding-3-small for the search by meaning,
                                   shopping-assistant (a chat model) for the assistant
Pipeline ──workload identity federation──► service connection sc-eshopmonolith-dev (Contributor on the group)
```

## 3. Configuration and secrets
| Where | What | Examples |
|---|---|---|
| Bicep app settings (`infra/main.bicep`) | everything that is not a secret, created with the resources | `KeyVault__Uri`, `AZURE_CLIENT_ID`, `ASPNETCORE_FORWARDEDHEADERS_ENABLED`, `AllowedHosts`, `Shop__PublicBaseUrl`, `Mcp__Enabled`, `BlobStorage__ServiceUri`, `BlobStorage__ContainerName`, `Email__Endpoint`, `Email__SenderAddress`, `APPLICATIONINSIGHTS_CONNECTION_STRING`, connection string `eShopMonolith` (`Authentication=Active Directory Default`, no password) |
| Bicep, per deployment | the readiness key, new every time | `Health__ReadyKey` |
| Key Vault, set **by hand** | the only real secrets | `Seed--Admin--Email`, `Seed--Admin--Password`, `PayPalUs--ClientId`, `PayPalUs--ClientSecret`, `PayPalUs--WebhookId` (`azure-setup.md`) |
| `appsettings.json` | defaults for every environment | log levels (EF Core commands and OpenIddict at *Warning*) |

`ASPNETCORE_ENVIRONMENT` is not set, so Azure runs as `Production`: no migrations at start-up, the admin is seeded in
the background work's first sweep. Every setting with its default: [`configuration.md`](configuration.md).

**Bicep owns the app settings**: a value changed in the portal is overwritten by the next deployment. Change it in
`main.bicep` and push.

## 4. Migrations in Azure
The app never migrates itself outside Development. The pipeline applies the bundle **before** the new app version is
deployed, so for a few minutes the **old** app runs on the **new** schema. Therefore every migration must be
**expand/contract**:
- **Expand** (deployment N): add tables, nullable columns or columns with a default; never rename or drop something the
  running version reads.
- **Contract** (deployment N+1 or later, once nothing reads it): drop or rename the old column.
- A migration that is already on `main` is never edited – add a new one.

## 5. Rollback: roll forward
There is no "undo" button, on purpose: the migration bundle only goes forward, and re-running an old deployment would
put old code on a new schema and old settings into Bicep's resources.

1. **Code or configuration is wrong** → revert the PR's merge commit on a `fix/` branch, let the branch build go green,
   merge its PR. The push to `main` deploys the previous behaviour through the normal pipeline. Thanks to
   expand/contract the schema stays compatible.
   ```powershell
   git switch main; git pull
   git switch -c fix/revert-<what>
   git revert -m 1 <merge commit>   # -m 1: keep main's side, undo what the PR brought in
   git push -u origin HEAD
   ```
   Not with GitHub's *Revert* button: its branch is called `revert-…`, a name the pipeline does not build.
2. **A migration itself is wrong** → fix it with a **new** migration in the same way (roll forward).
3. **Data is lost or broken** (disaster only) → point-in-time restore of the database to a **new** database, check it,
   then point the app to it (or copy the data back). Azure SQL keeps 7 days of point-in-time backups by default:
   ```powershell
   $server = az sql server list -g rg-eshopmonolith --query "[0].name" -o tsv
   az sql db restore -g rg-eshopmonolith -s $server -n sqldb-eshopmonolith-dev `
     --dest-name sqldb-eshopmonolith-dev-restored --time "2026-11-18T10:00:00Z"
   ```
   A restored database is a second database and is billed as one – delete it when done.

A deployment that fails its smoke test leaves the new version running: fix forward the same way.

## 6. Check a deployment
- The run's *Smoke test* step; Application Insights (`azure-setup.md`, Telemetry).
- `/health` → `Healthy` (process up). `/health/ready` only with the current key (`azure-setup.md`, "Check it").
- `az webapp log tail -g rg-eshopmonolith -n <app>`.
