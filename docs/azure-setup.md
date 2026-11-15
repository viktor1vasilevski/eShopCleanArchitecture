# Azure setup (dev environment)

Everything in Azure is created by `infra/main.bicep` through the pipeline (`azure-pipelines.yml`, stage `Deploy_Dev`).
Only the one-time bootstrap below is done by hand, because the pipeline's own permissions come from it.
Plan and decisions: [`docs/prompts/08-azure.md`](prompts/08-azure.md).

## What gets created and what it costs
| Resource | Name (dev) | Cost |
|---|---|---|
| Resource group | `rg-eshopmonolith` (West Europe) | free |
| User-assigned managed identity | `id-eshopmonolith-dev` | free |
| App Service plan **F1** (Linux) + web app | `plan-eshopmonolith-dev`, `app-eshopmonolith-dev-<suffix>` | free (60 CPU min/day, no Always On) |
| Azure SQL server + serverless database (**free offer**) | `sql-eshopmonolith-dev-<suffix>` (Germany West Central), `sqldb-eshopmonolith-dev` | free up to 100k vCore-s + 32 GB/month; **past that it is billed** (`freeLimitExhaustionBehavior: BillOverUsage`, set in the portal and in Bicep – cannot be switched back to "pause at the limit"). Auto-pause after 15 idle minutes; each wake-up costs at least 15 min × 0.5 vCore = 450 vCore-s |
| Key Vault (Standard, RBAC) | `kv-eshopmono-dev-<suffix>` | cents |
| Storage account (Standard LRS) + container `product-images` | `steshopmonodev<suffix>` | cents |
| Email Communication Service + Azure-managed domain + Communication Services | `ecs-…`, `acs-eshopmonolith-dev-<suffix>` | ~0.00025 USD per e-mail |
| Log Analytics workspace (pay-as-you-go, **daily cap 0.1 GB**, 30 days) + workspace-based Application Insights (Phase 9) | `log-eshopmonolith-dev`, `appi-eshopmonolith-dev` | free within 5 GB/month per billing account; above that ~2.3 USD/GB (region-dependent). The cap allows ~3 GB/month at most. |

Expected total: **0 to a few cents per month**. No Service Bus or Functions (eShopAzure has them).

**F1 note**: the app sleeps after ~20 idle minutes. The outbox sender runs inside the app, so e-mails of an order wait
until the app is awake again – nothing is lost (Phase 7).

**Keeping the database asleep (Phase 18)**: the free amount (100,000 vCore-s) is about 55 awake hours a month at the
0.5 vCore minimum. Only visitors, a real outbox message and deployments wake the database: the app does not poll and
does nothing at start-up (`docs/architecture.md`, "Order e-mails"). A push that changes only `docs/`, `README.md` or
`CLAUDE.md` does not deploy. To check: Application Insights → Metrics → `shop.database.connections`, split by `source`
– `background` should be (almost) zero while nobody uses the shop.

**Budget**: a monthly budget of **10 USD** with e-mail alerts is set **by hand** in the portal (Cost Management →
Budgets), not in Bicep: it holds the owner's e-mail address, which does not belong in the repo.

## No keys or passwords anywhere
- The web app uses its **managed identity** for SQL (`Authentication=Active Directory Default`), Blob Storage, Key Vault
  and Communication Services, and to send telemetry to Application Insights. SQL is Entra-only; the storage account
  has shared keys disabled; Application Insights has local (key) auth disabled, so its connection string is only an
  address.
- The pipeline uses **workload identity federation** (no client secret).
- The only secrets – the first admin's e-mail and password – are set by you in Key Vault and never leave it.

## One-time bootstrap (done 2026-11-09)
Run in your own PowerShell window, signed in with `az login` to *Subscription 2*.

1. Resource group:
   ```powershell
   az group create -n rg-eshopmonolith -l westeurope
   ```
2. Entra group for the SQL admins, with you as a member:
   ```powershell
   $me = az ad signed-in-user show --query id -o tsv
   az ad group create --display-name sg-eshopmonolith-sql-admins --mail-nickname sg-eshopmonolith-sql-admins
   az ad group member add --group sg-eshopmonolith-sql-admins --member-id $me
   ```
3. Azure DevOps → project `E` → *Project settings* → *Service connections* → *New* → *Azure Resource Manager* →
   *Workload identity federation (automatic)* → scope *Resource group* `rg-eshopmonolith`, name **`sc-eshopmonolith-dev`**.
   This gives its service principal *Contributor* on the resource group.
4. The service principal (object id `00d663ad-…`) needs two more things:
   ```powershell
   $sp = "00d663ad-4379-4243-b975-caac54e9ef24"
   # (a) SQL admin: runs the migrations and creates the app's database user.
   az ad group member add --group sg-eshopmonolith-sql-admins --member-id $sp
   ```
   (b) *Role Based Access Control Administrator* on the resource group, **limited by a condition** to the five roles
   Bicep assigns. `az role assignment create --condition` fails in Windows PowerShell 5.1 (quoting), so the
   assignment is created with `az rest` and a JSON body file:
   ```powershell
   $sub = "a8990ab2-16a8-4016-a646-453a78defa60"
   $scope = "/subscriptions/$sub/resourceGroups/rg-eshopmonolith"
   $roles = "{4633458b-17de-408a-b874-0445c86b69e6, b86a8fe4-44ce-4948-aee5-eccb2c155cd7, ba92f5b4-2d11-453d-a403-e96b0029c9fe, 09976791-48a7-449e-bb21-39d1a415f350, 3913510d-42f4-4e42-8a64-420c390055eb}"
   $condition = "((!(ActionMatches{'Microsoft.Authorization/roleAssignments/write'})) OR (@Request[Microsoft.Authorization/roleAssignments:RoleDefinitionId] ForAnyOfAnyValues:GuidEquals $roles)) AND ((!(ActionMatches{'Microsoft.Authorization/roleAssignments/delete'})) OR (@Resource[Microsoft.Authorization/roleAssignments:RoleDefinitionId] ForAnyOfAnyValues:GuidEquals $roles))"
   @{ properties = @{
        roleDefinitionId = "/subscriptions/$sub/providers/Microsoft.Authorization/roleDefinitions/f58310d9-a9f6-439a-9e8d-f62e7b41a168"
        principalId = $sp; principalType = "ServicePrincipal"
        condition = $condition; conditionVersion = "2.0" } } | ConvertTo-Json -Depth 5 | Out-File body.json -Encoding ascii
   az rest --method put --url "https://management.azure.com$scope/providers/Microsoft.Authorization/roleAssignments/$([guid]::NewGuid())?api-version=2022-04-01" --body "@body.json"
   Remove-Item body.json
   ```
   The five roles: Key Vault Secrets User (app reads secrets), Key Vault Secrets Officer (you set them), Storage Blob
   Data Contributor (app + you), Communication and Email Service Owner (app sends e-mail), Monitoring Metrics
   Publisher (app sends telemetry, Phase 9).

   **Phase 9 – existing setup (done once, before the first push with telemetry):** the assignment from (b) was
   created with four roles. Add the fifth by updating the **same** assignment's condition (a PUT on its existing
   name replaces the condition; nothing else changes). Without this, the deployment fails with *AuthorizationFailed*
   on `telemetryPublisherForApp`.
   ```powershell
   $sub = "a8990ab2-16a8-4016-a646-453a78defa60"
   $scope = "/subscriptions/$sub/resourceGroups/rg-eshopmonolith"
   $sp = "00d663ad-4379-4243-b975-caac54e9ef24"
   # The existing "Role Based Access Control Administrator" assignment of the pipeline's service principal:
   $name = az role assignment list --assignee $sp --scope $scope --role f58310d9-a9f6-439a-9e8d-f62e7b41a168 --query "[0].name" -o tsv
   $roles = "{4633458b-17de-408a-b874-0445c86b69e6, b86a8fe4-44ce-4948-aee5-eccb2c155cd7, ba92f5b4-2d11-453d-a403-e96b0029c9fe, 09976791-48a7-449e-bb21-39d1a415f350, 3913510d-42f4-4e42-8a64-420c390055eb}"
   $condition = "((!(ActionMatches{'Microsoft.Authorization/roleAssignments/write'})) OR (@Request[Microsoft.Authorization/roleAssignments:RoleDefinitionId] ForAnyOfAnyValues:GuidEquals $roles)) AND ((!(ActionMatches{'Microsoft.Authorization/roleAssignments/delete'})) OR (@Resource[Microsoft.Authorization/roleAssignments:RoleDefinitionId] ForAnyOfAnyValues:GuidEquals $roles))"
   @{ properties = @{
        roleDefinitionId = "/subscriptions/$sub/providers/Microsoft.Authorization/roleDefinitions/f58310d9-a9f6-439a-9e8d-f62e7b41a168"
        principalId = $sp; principalType = "ServicePrincipal"
        condition = $condition; conditionVersion = "2.0" } } | ConvertTo-Json -Depth 5 | Out-File body.json -Encoding ascii
   az rest --method put --url "https://management.azure.com$scope/providers/Microsoft.Authorization/roleAssignments/$($name)?api-version=2022-04-01" --body "@body.json"
   Remove-Item body.json
   # Check: the condition now lists five GUIDs.
   az role assignment list --assignee $sp --scope $scope --role f58310d9-a9f6-439a-9e8d-f62e7b41a168 --query "[0].condition" -o tsv
   ```

5. Azure DevOps → *Pipelines* → *Environments* → *New environment* → name **`eshopmonolith-dev`**, resource *None*.
   It is **not** created automatically (run #274 failed without it). On the first run, *Permit* the pipeline to use the
   environment and the service connection.

6. Environment `eshopmonolith-dev` → *Approvals and checks* → *+* → **Exclusive lock** → *Create*. Only one run
   deploys at a time; a second quick push waits instead of running migrations and a deployment in parallel. Cost: 0.

7. Branch policies on `main` (Phase 12). Azure Repos Git ignores the YAML `pr:` block, so PR builds need a
   build-validation policy. Run in a separate PowerShell window; take the two ids from the first two commands:
   ```powershell
   az repos show --repository eShopMonolith --org https://dev.azure.com/viktorvasilevski2 --project E --query id -o tsv
   az pipelines show --name eShopMonolith --org https://dev.azure.com/viktorvasilevski2 --project E --query id -o tsv
   az repos policy build create --org https://dev.azure.com/viktorvasilevski2 --project E `
     --repository-id <repoId> --branch main --build-definition-id <pipelineId> `
     --blocking true --enabled true --queue-on-source-update-only false --manual-queue-only false `
     --display-name "Build" --valid-duration 0
   az repos policy approver-count create --org https://dev.azure.com/viktorvasilevski2 --project E `
     --repository-id <repoId> --branch main --blocking true --enabled true `
     --minimum-approver-count 1 --creator-vote-counts true --allow-downvotes false --reset-on-source-push false
   # Check: two policies.
   az repos policy list --org https://dev.azure.com/viktorvasilevski2 --project E --query "[].type.displayName" -o tsv
   ```
   "Require a pull request" (1 approver, own vote counts) makes every change go through a PR without needing a second
   person. Direct pushes to `main` are refused. Cost: 0.

   **Since 2026-11-13 the "Build" policy is switched off** (owner's decision): a push to a branch with a known prefix
   builds and tests the branch already (`azure-pipelines.yml`), and a second build for every PR only made the owner
   wait. The way of working is now: branch → push (Build) → **green** → PR → approve → complete. The PR no longer
   blocks a red build – check the branch's run before completing. The push to `main` still builds before it deploys.
   ```powershell
   # The policy's id, then switch it off (its settings stay; --enabled true switches it on again).
   az repos policy list --org https://dev.azure.com/viktorvasilevski2 --project E `
     --query "[?type.displayName=='Build'].{id:id, enabled:isEnabled}" -o table
   az repos policy build update --id <id> --enabled false --org https://dev.azure.com/viktorvasilevski2 --project E
   ```

`Microsoft.Communication` was already registered on the subscription for eShopAzure. On a new subscription:
`az provider register --namespace Microsoft.Communication`.

## Preview a change before pushing
```powershell
az deployment group what-if -g rg-eshopmonolith -f infra/main.bicep -p infra/main.dev.bicepparam
```
The pipeline runs the same what-if before every deployment (step *Preview infrastructure changes*, not blocking).

## After the first green deployment: the admin account
The app seeds the roles and – only when `Seed:Admin:Email` and `Seed:Admin:Password` exist – the admin once per app
start, in the background work's first sweep: right after the first request that uses the database (not at start-up,
Phase 18). Set the secrets in Key Vault (you have *Key Vault Secrets Officer*), restart the app, then open any page
that reads the database (e.g. the shop's home page); a few seconds later the admin can sign in. If the portal says the secret is
"in a deleted but recoverable state", open *Manage deleted secrets* → *Recover*, then add a *New Version*.
```powershell
$kv = az keyvault list -g rg-eshopmonolith --query "[0].name" -o tsv
$app = az webapp list -g rg-eshopmonolith --query "[0].name" -o tsv
az keyvault secret set --vault-name $kv --name Seed--Admin--Email --value "<your admin e-mail>"
$pw = Read-Host "Admin password" -AsSecureString
az keyvault secret set --vault-name $kv --name Seed--Admin--Password --value ([System.Net.NetworkCredential]::new('', $pw).Password)
az webapp restart -g rg-eshopmonolith -n $app
```
(`Read-Host -AsSecureString` keeps the password out of the console history.) The password must meet the Identity
policy (8+ characters, upper, lower, digit, symbol). After the admin exists, the secrets are no longer needed for
login – changing the password happens in the app.

### Two-factor sign-in (Phase 16)
The admin area needs a second factor. The **first sign-in after the deploy** leads to *Set up two-factor sign-in*:
have your phone ready, scan the QR code, enter the code, and keep the 10 recovery codes safe (they are shown once).
Until it is set up, `/mcp` answers 401 as well – the API key is not a way around the second factor.

**Lost the phone and every recovery code?** There is no self-service way back (it would be another way in). Reset the
second factor in the database – it is the same as "Reset authenticator" on the admin page. Azure portal → the SQL
database → *Query editor* (sign in with Entra; you are in the SQL admin group; allow your IP when the portal asks):
```sql
DECLARE @id nvarchar(450) = (SELECT Id FROM AspNetUsers WHERE NormalizedEmail = UPPER(N'<your admin e-mail>'));
UPDATE AspNetUsers SET TwoFactorEnabled = 0, SecurityStamp = CONVERT(nvarchar(36), NEWID()) WHERE Id = @id;
DELETE FROM AspNetUserTokens WHERE UserId = @id AND Name IN (N'AuthenticatorKey', N'RecoveryCodes');
```
Then sign in with the password: the set-up page shows a new QR code. Remove your IP from the SQL firewall afterwards.

## MCP server (Phase 11)
Optional. The remote MCP server (`/mcp`, see the README) is **off** until two Key Vault secrets exist; until then
`/mcp` answers 404. No new resource and no Bicep parameter: the app already loads every Key Vault secret at startup
with its managed identity (`Mcp--ApiKey` → `Mcp:ApiKey`). Cost: 0.
```powershell
$kv = az keyvault list -g rg-eshopmonolith --query "[0].name" -o tsv
$app = az webapp list -g rg-eshopmonolith --query "[0].name" -o tsv
# 48 random bytes as base64 (64 characters). Use a NEW key here, not the one from your local User Secrets.
$key = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(48))
az keyvault secret set --vault-name $kv --name Mcp--ApiKey --value $key --output none
az keyvault secret set --vault-name $kv --name Mcp--AdminUserEmail --value "<the admin's e-mail>" --output none
az webapp restart -g rg-eshopmonolith -n $app
Set-Clipboard $key   # paste it into the Claude app's connector (Request headers → Authorization: Bearer <key>)
Remove-Variable key
```
(`--output none` keeps the secret's value out of the console.) Check: `POST https://<app>.azurewebsites.net/mcp`
without a key → 401 (before the secrets: 404).
- **Rotate the key**: run the block again (a new secret version) – the old key stops working after the restart; update
  the connector's header.
- **Switch MCP off**: `az keyvault secret delete --vault-name $kv --name Mcp--ApiKey`, then restart.
- The e-mail must belong to an existing user in role `Admin`; otherwise every call is answered 401 and the log has an
  *Error* entry "the user of Mcp:AdminUserEmail does not exist, is not an admin or is locked out".
- The API key is a full admin login without a second factor. In the Claude app keep all write tools on
  **"ask every time"** (prompt injection through review texts and names – README, section MCP).

## Check it
- `https://<app>.azurewebsites.net/health` → `Healthy` (process up); `/health/ready` → database + blob storage (the
  pipeline's smoke test asks this one, so a deployment that cannot reach its data fails).
- `/health/ready` answers only with the key of the current deployment (Phase 19); without it: 404, and the database is
  not touched. The key is new for every deployment and stored nowhere but in the app's settings. To ask by hand:
  ```powershell
  $app = az webapp list -g rg-eshopmonolith --query "[0].name" -o tsv
  $key = az webapp config appsettings list -g rg-eshopmonolith -n $app --query "[?name=='Health__ReadyKey'].value | [0]" -o tsv
  Invoke-WebRequest "https://$app.azurewebsites.net/health/ready" -Headers @{ 'X-Health-Key' = $key }
  ```
- A what-if or deployment **by hand** needs a key in the environment (the parameter file reads it; without it the file
  does not compile):
  `$env:HEALTH_READY_KEY = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))`
- App Service *Health check* (`healthCheckPath: /health`) is set only on paid plans (B1+). On F1 it cannot replace an
  instance, and its ping every minute would keep the free app and the serverless database awake.
- Log in as admin, upload a product image, place an order → an e-mail from `DoNotReply@<guid>.azurecomm.net`
  (check the spam folder).
- Logs: `az webapp log tail -g rg-eshopmonolith -n <app>` (after `az webapp log config --application-logging filesystem`).

## Telemetry (Application Insights, Phase 9)
Portal → `appi-eshopmonolith-dev`. Data arrives 1–3 minutes after the request.
- **Transaction search** / **Performance** → a request → *end-to-end transaction*: the request, its SQL queries,
  Blob Storage calls and – for a checkout – the `Checkout` span, as one timeline.
- **Failures** → exceptions with their log entry (`Unhandled exception in GET /…`).
- **The trace id from the error page** ("Trace ID: …") finds that exact request. *Logs* (KQL):
  ```kusto
  union AppRequests, AppDependencies, AppTraces, AppExceptions
  | where OperationId == "<trace id from the error page>"
  | order by TimeGenerated asc
  ```
- Business metrics (*Metrics* → namespace *azure.applicationinsights* / custom, or KQL):
  ```kusto
  AppMetrics
  | where Name in ("shop.orders.placed", "shop.orders.status_changes", "shop.outbox.messages")
  | summarize sum(Sum) by Name, bin(TimeGenerated, 1h)
  ```
- Outbox e-mails: `Outbox.ProcessDue` → `Outbox.Send` spans (background work, no HTTP request).
- Ingestion so far today (cost check): workspace `log-eshopmonolith-dev` → *Usage and estimated costs*. At the daily
  cap (0.1 GB) ingestion stops until midnight UTC and a banner says so.

## Delete the environment
```powershell
az group delete -n rg-eshopmonolith --yes
az keyvault purge -n <kv-name> -l westeurope   # optional: soft-deleted vaults keep the name for 7 days
```
The Entra group `sg-eshopmonolith-sql-admins` and the service connection stay; delete them by hand if no longer needed.
