# Azure setup (dev environment)

Everything in Azure is created by `infra/main.bicep` through the pipeline (`azure-pipelines.yml`, stage `Deploy_Dev`,
described in [`deployment.md`](deployment.md)). Only the one-time bootstrap below is done by hand, because the
pipeline's own permissions come from it.
Plan and decisions: [`docs/prompts/08-azure.md`](prompts/08-azure.md).

## What gets created and what it costs
| Resource | Name (dev) | Cost |
|---|---|---|
| Resource group | `rg-eshopmonolith` (West Europe) | free |
| User-assigned managed identity | `id-eshopmonolith-dev` | free |
| App Service plan **F1** (Linux) + web app | `plan-eshopmonolith-dev`, `app-eshopmonolith-dev-<suffix>` | free (60 CPU min/day, no Always On) |
| Azure SQL server + serverless database (**free offer**) | `sql-eshopmonolith-dev-<suffix>` (Germany West Central), `sqldb-eshopmonolith-dev` | free up to 100k vCore-s + 32 GB/month; **never billed**: past the free amount the database pauses until the next month (`freeLimitExhaustionBehavior: AutoPause`, since 2026-11-23). With AutoPause Azure accepts only the default auto-pause delay (60 idle minutes), min capacity (0.5 vCore) and max size (32 GB), so Bicep does not set them; each wake-up uses at least 60 min × 0.5 vCore = 1,800 vCore-s (about 55 wake-ups a month). An existing database cannot be switched from `BillOverUsage` to `AutoPause` – it has to be deleted and redeployed |
| Key Vault (Standard, RBAC) | `kv-eshopmono-dev-<suffix>` | cents |
| Storage account (Standard LRS) + container `product-images` | `steshopmonodev<suffix>` | cents |
| Email Communication Service + Azure-managed domain + Communication Services | `ecs-…`, `acs-eshopmonolith-dev-<suffix>` | ~0.00025 USD per e-mail |
| Log Analytics workspace (pay-as-you-go, **daily cap 0.1 GB**, 30 days) + workspace-based Application Insights (Phase 9) | `log-eshopmonolith-dev`, `appi-eshopmonolith-dev` | free within 5 GB/month per billing account; above that ~2.3 USD/GB (region-dependent). The cap allows ~3 GB/month at most. |
| Failure alert: a log search rule once a day + an action group with one e-mail receiver (Phase 43) | `alert-eshopmonolith-dev-failures`, `ag-eshopmonolith-dev` | at most ~0.50 USD a month; the first 1,000 e-mails a month are free |
| Azure OpenAI account (S0, keys off) + deployment `text-embedding-3-small` (Global Standard, 10K tokens/min) (Phase 41) | `oai-eshopmonolith-dev-<suffix>` (West Europe; `openAiLocation` if the region lacks the model) | no monthly fee; ≈ 0.022 USD per million tokens – under a cent a month for the shop. The capacity caps the worst case at ~0.30 USD a day |
| Deployment `shopping-assistant` in the same account: `gpt-6-luna` (Global Standard, 10K tokens/min) (Phase 42; model and version are the parameters `assistantModel`, `assistantModelVersion`) | – | 0.10 / 0.50 USD per million input / output tokens – about 0.50 USD per 1,000 messages. The capacity caps the worst case at ~2 USD a day |

Expected total: **about 0.50 USD per month**, almost all of it the alert. No Service Bus or Functions (eShopAzure has them).

**F1 note**: the app falls asleep mostly 1 to 2 hours after the last request (measured in December 2026; Azure
promises no time). The outbox sender runs inside the app, so e-mails of an order wait
until the app is awake again – nothing is lost (Phase 7).

**Keeping the database asleep (Phase 18)**: the free amount (100,000 vCore-s) is about 55 awake hours a month at the
0.5 vCore minimum. Only visitors, a real outbox message and deployments wake the database: the app does not poll and
does nothing at start-up, and the platform's own request at a start does not reach a page (Phase 53;
`docs/architecture.md`, "Order e-mails"). A push that changes only `docs/`, `README.md` or
`CLAUDE.md` does not deploy. To check: Application Insights → Metrics → `shop.database.connections`, split by `source`
– `background` should be (almost) zero while nobody uses the shop.

**Budget**: a monthly budget of **10 USD** with e-mail alerts is set **by hand** in the portal (Cost Management →
Budgets), not in Bicep: it holds the owner's e-mail address, which does not belong in the repo.

## No keys or passwords anywhere
- The web app uses its **managed identity** for SQL (`Authentication=Active Directory Default`), Blob Storage, Key Vault
  and Communication Services, to send telemetry to Application Insights and to call the embedding model in Azure
  OpenAI. SQL is Entra-only; the storage account has shared keys disabled; Application Insights and Azure OpenAI have
  local (key) auth disabled, so the connection string and the endpoint are only addresses.
- The pipeline uses **workload identity federation** (no client secret).
- The only secrets – the first admin's e-mail and password, and the keys of PayPal's sandbox – are set by you in Key Vault. No
  file, pipeline or log contains them.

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
4. The service principal (object id `<sp-object-id>`) needs two more things:
   ```powershell
   $sp = "<sp-object-id>"
   # (a) SQL admin: runs the migrations and creates the app's database user.
   az ad group member add --group sg-eshopmonolith-sql-admins --member-id $sp
   ```
   (b) *Role Based Access Control Administrator* on the resource group, **limited by a condition** to the six roles
   Bicep assigns. `az role assignment create --condition` fails in Windows PowerShell 5.1 (quoting), so the
   assignment is created with `az rest` and a JSON body file:
   ```powershell
   $sub = "<subscription-id>"
   $scope = "/subscriptions/$sub/resourceGroups/rg-eshopmonolith"
   $roles = "{4633458b-17de-408a-b874-0445c86b69e6, b86a8fe4-44ce-4948-aee5-eccb2c155cd7, ba92f5b4-2d11-453d-a403-e96b0029c9fe, 09976791-48a7-449e-bb21-39d1a415f350, 3913510d-42f4-4e42-8a64-420c390055eb, 5e0bd9bd-7b93-4f28-af87-19fc36ad61bd}"
   $condition = "((!(ActionMatches{'Microsoft.Authorization/roleAssignments/write'})) OR (@Request[Microsoft.Authorization/roleAssignments:RoleDefinitionId] ForAnyOfAnyValues:GuidEquals $roles)) AND ((!(ActionMatches{'Microsoft.Authorization/roleAssignments/delete'})) OR (@Resource[Microsoft.Authorization/roleAssignments:RoleDefinitionId] ForAnyOfAnyValues:GuidEquals $roles))"
   @{ properties = @{
        roleDefinitionId = "/subscriptions/$sub/providers/Microsoft.Authorization/roleDefinitions/f58310d9-a9f6-439a-9e8d-f62e7b41a168"
        principalId = $sp; principalType = "ServicePrincipal"
        condition = $condition; conditionVersion = "2.0" } } | ConvertTo-Json -Depth 5 | Out-File body.json -Encoding ascii
   az rest --method put --url "https://management.azure.com$scope/providers/Microsoft.Authorization/roleAssignments/$([guid]::NewGuid())?api-version=2022-04-01" --body "@body.json"
   Remove-Item body.json
   ```
   The six roles: Key Vault Secrets User (app reads secrets), Key Vault Secrets Officer (you set them), Storage Blob
   Data Contributor (app + you), Communication and Email Service Owner (app sends e-mail), Monitoring Metrics
   Publisher (app sends telemetry, Phase 9), Cognitive Services OpenAI User (app + you call the embedding model,
   Phase 41).

   **Existing setup – adding a role (Phase 9 added the fifth, Phase 41 the sixth):** update the **same** assignment's
   condition (a PUT on its existing name replaces the condition; nothing else changes), **before the first push to
   `main` that assigns the new role**. Without this, the deployment fails with *AuthorizationFailed* on the new role
   assignment (Phase 41: `openAiUserForApp`).
   ```powershell
   $sub = "<subscription-id>"
   $scope = "/subscriptions/$sub/resourceGroups/rg-eshopmonolith"
   $sp = "<sp-object-id>"
   # The existing "Role Based Access Control Administrator" assignment of the pipeline's service principal:
   $name = az role assignment list --assignee $sp --scope $scope --role f58310d9-a9f6-439a-9e8d-f62e7b41a168 --query "[0].name" -o tsv
   $roles = "{4633458b-17de-408a-b874-0445c86b69e6, b86a8fe4-44ce-4948-aee5-eccb2c155cd7, ba92f5b4-2d11-453d-a403-e96b0029c9fe, 09976791-48a7-449e-bb21-39d1a415f350, 3913510d-42f4-4e42-8a64-420c390055eb, 5e0bd9bd-7b93-4f28-af87-19fc36ad61bd}"
   $condition = "((!(ActionMatches{'Microsoft.Authorization/roleAssignments/write'})) OR (@Request[Microsoft.Authorization/roleAssignments:RoleDefinitionId] ForAnyOfAnyValues:GuidEquals $roles)) AND ((!(ActionMatches{'Microsoft.Authorization/roleAssignments/delete'})) OR (@Resource[Microsoft.Authorization/roleAssignments:RoleDefinitionId] ForAnyOfAnyValues:GuidEquals $roles))"
   @{ properties = @{
        roleDefinitionId = "/subscriptions/$sub/providers/Microsoft.Authorization/roleDefinitions/f58310d9-a9f6-439a-9e8d-f62e7b41a168"
        principalId = $sp; principalType = "ServicePrincipal"
        condition = $condition; conditionVersion = "2.0" } } | ConvertTo-Json -Depth 5 | Out-File body.json -Encoding ascii
   az rest --method put --url "https://management.azure.com$scope/providers/Microsoft.Authorization/roleAssignments/$($name)?api-version=2022-04-01" --body "@body.json"
   Remove-Item body.json
   # Check: the condition now lists six GUIDs.
   az role assignment list --assignee $sp --scope $scope --role f58310d9-a9f6-439a-9e8d-f62e7b41a168 --query "[0].condition" -o tsv
   ```

5. Azure DevOps → *Pipelines* → *Environments* → *New environment* → name **`eshopmonolith-dev`**, resource *None*.
   It is **not** created automatically (run #274 failed without it). On the first run, *Permit* the pipeline to use the
   environment and the service connection.

6. Environment `eshopmonolith-dev` → *Approvals and checks* → *+* → **Exclusive lock** → *Create*. Only one run
   deploys at a time; a second quick push waits instead of running migrations and a deployment in parallel. Cost: 0.

7. GitHub as the source of the pipeline (Phase 38). The code is in `viktor1vasilevski/eShopCleanArchitecture`; the
   pipeline `eShopMonolith` stays in Azure DevOps, so its history and its permissions on the environment and on
   `sc-eshopmonolith-dev` stay too. Cost: 0.
   - Pipeline `eShopMonolith` → *Edit* → its triggers and source settings (*Get sources*) → GitHub → *Authorize using
     OAuth*, signed in to GitHub as the owner. This creates the service connection **`github-viktor1vasilevski`**.
   - There: the repository above, default branch `main`, YAML file `azure-pipelines.yml`.
   - With OAuth the pipeline acts on GitHub as the owner: run statuses appear under the owner's name, and the pipeline
     can no longer read the code if the authorization is revoked on GitHub (then authorize the connection again).
   - The override of the YAML triggers stays **off**: the triggers live in `azure-pipelines.yml`, `pr: none` included.
   - *Save*, not *Save & queue*: a run on `main` deploys.

8. Merge settings of the GitHub repository: merge commits only, the source branch is deleted after the merge.
   ```powershell
   gh api -X PATCH repos/viktor1vasilevski/eShopCleanArchitecture -F allow_merge_commit=true `
     -F allow_squash_merge=false -F allow_rebase_merge=false -F delete_branch_on_merge=true
   ```

9. Protection of `main` (done 2026-12-20, when the repository became public; free for a public repository). GitHub →
   *Settings* → *Branches* → classic branch protection rule for `main`:
   - *Require a pull request before merging*: **on**, *Require approvals* **off** – there is one developer, and an author
     cannot approve their own PR.
   - *Do not allow bypassing the above settings*: **on** – without it the owner, as an administrator, could still push
     directly.
   - *Allow force pushes* and *Allow deletions*: **off**.
   - *Require status checks to pass before merging*: **on**, with the check `eShopMonolith` (the pipeline's run; GitHub
     offers it in the search box after a run). Every PR gets a result, also one with only documentation
     ([`deployment.md`](deployment.md#stage-changes)). *Require branches to be up to date before merging* stays **off**:
     `main` builds and tests again before it deploys.

   Check: `gh api repos/viktor1vasilevski/eShopCleanArchitecture/branches/main/protection`. What it means for daily work:
   [`ways-of-working.md`](ways-of-working.md#4-git-and-ci).

10. Security of the GitHub repository (free for a public one). GitHub → *Settings* → the security page:
    - *Secret scanning* and its *Push protection*: **on** – a push that contains a known kind of key is refused before it
      becomes public.
    - *Dependabot alerts*: **on** – a warning when a package gets a known vulnerability.
    - *Dependabot security updates*: **on** – a pull request with the patched version. Switch it on only when
      `.github/dependabot.yml` is on `main`: that file names the branches `chore/…`, which the pipeline builds. The monthly
      updates need no setting, only that file. What to do with a PR: [`ways-of-working.md`](ways-of-working.md#package-updates).

    Check: `gh api repos/viktor1vasilevski/eShopCleanArchitecture --jq .security_and_analysis`.

11. The address for the failure alert (Phase 43). It is personal data and the repository is public, so it is a variable of
    the pipeline: Azure DevOps → *Pipelines* → `eShopMonolith` → *Edit* → *Variables* → *New variable*: name
    **`alertEmail`**, value = the address, *Keep this value secret* **on**. Without it the deployment stops before it
    changes anything. Bicep puts it into the action group.

    **After the first deployment, confirm the address**: Azure sends it a one-time code, valid for 30 minutes. Enter it in
    the portal on the action group `ag-eshopmonolith-dev` (*Resend* there sends a new one). Until then neither alerts nor
    tests are sent, although the receiver's status already says *Enabled*. Once per address and tenant, also for the
    address of the Azure account itself. Then *Test* → *Log search alert*: the e-mail comes within several minutes.

`Microsoft.Communication` was already registered on the subscription for eShopAzure. On a new subscription:
`az provider register --namespace Microsoft.Communication`.

## Preview a change before pushing
```powershell
$env:HEALTH_READY_KEY = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
$env:ALERT_EMAIL = 'alerts@example.com'   # any address: a preview sends nothing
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
az keyvault secret set --vault-name $kv --name Seed--Admin--Email --value "<your admin e-mail>" --output none
$pw = Read-Host "Admin password" -AsSecureString
az keyvault secret set --vault-name $kv --name Seed--Admin--Password --value ([System.Net.NetworkCredential]::new('', $pw).Password) --output none
az webapp restart -g rg-eshopmonolith -n $app
```
(`Read-Host -AsSecureString` keeps the password out of the console history, `--output none` off the screen.) The password must meet the Identity
policy (8+ characters, upper, lower, digit, symbol). After the admin exists, the secrets are no longer needed for
login – changing the password happens in the app.

### Two-factor sign-in (Phase 16)
The admin area needs a second factor. The **first sign-in after the deploy** leads to *Set up two-factor sign-in*:
have your phone ready, scan the QR code, enter the code, and keep the 10 recovery codes safe (they are shown once).
Until it is set up, nobody can connect Claude to `/mcp` either: the consent page requires the second factor.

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
Optional. The remote MCP server (`/mcp`) and its OAuth sign-in exist when the app setting `Mcp__Enabled` is `true`.
Bicep sets it (`infra/main.bicep`); `'false'` there plus a push switches it off (`/mcp` → 404). No secret and no Key
Vault entry: the only way in is a token the admin approves after signing in with the second factor. Cost: 0.

Connecting Claude (in **one browser**), checking, disconnecting and "ask every time":
[`mcp-server.md`](mcp-server.md).

## PayPal (Phase 48)
Optional. Without the keys the shop offers payment on delivery only. Only PayPal's **sandbox**: no real payment is possible.
No new resource, permission or monthly cost. Azure and the developer's computer share one sandbox app for now, so Azure also hears of
payments made locally; it does not know them and answers 200, but each such message can wake the database for an hour.

### Switch it on
1. **Tell PayPal the address.** [developer.paypal.com](https://developer.paypal.com) → *Apps & Credentials* → **Sandbox** → the
   shop's app → *Webhooks* → *Add webhook*: the URL is `https://<app>.azurewebsites.net/webhooks/paypal`, the events are
   **Checkout order approved** and **Payment capture completed**. Save; the list then shows the **Webhook ID**.
2. **Put the three values into Key Vault**, in your own PowerShell window (`az login` first). They are typed at a prompt, so they
   are neither on the screen nor in the console's history. Paste with a **right click**; Ctrl+V may enter one wrong character, and
   the number of characters shows it: the keys have about 80, the webhook id 17.
   ```powershell
   $kv = az keyvault list -g rg-eshopmonolith --query "[0].name" -o tsv
   $app = az webapp list -g rg-eshopmonolith --query "[0].name" -o tsv
   function Set-PayPalSecret($name) {
       $typed = Read-Host "$name (right click to paste)" -AsSecureString
       $value = [System.Net.NetworkCredential]::new('', $typed).Password.Trim()
       az keyvault secret set --vault-name $kv --name "PayPalUs--$name" "--value=$value" --output none
       if ($LASTEXITCODE -eq 0) { "$name saved, $($value.Length) characters" } else { "$name was NOT saved" }
   }
   'ClientId', 'ClientSecret', 'WebhookId' | ForEach-Object { Set-PayPalSecret $_ }
   ```
   Set all three in one go: with a key missing the app does not start.
3. **Restart**, because the app reads Key Vault only when it starts:
   ```powershell
   az webapp restart -g rg-eshopmonolith -n $app
   ```
4. **Check**: the address answers 400 (it is on and refuses a message without a signature); 404 means it is still off. The old
   version answers for a minute or two after the restart, so try again before looking for a mistake.
   ```powershell
   curl.exe -s -o NUL -w "%{http_code}" -X POST -d "{}" "https://$app.azurewebsites.net/webhooks/paypal"
   ```
   Then try it: go to checkout and on to PayPal, **sign out of the shop in a second tab**, and only then approve as the sandbox
   buyer. The shop asks you to sign in, so your return proves nothing. Wait half a minute, sign in: the order is *Placed*.

### Change a key
Add a second secret in PayPal's app, set it with `Set-PayPalSecret ClientSecret` (step 2 defines it), restart, pay once, and only
then remove the old secret at PayPal. While the keys are shared, the User Secrets on the developer's computer need the new one too.
Keys of **another** PayPal app: first settle everything, as below, because it does not know the old payments; it also needs a webhook of its own.

### Switch it off
Without the keys the shop no longer asks PayPal: an open payment would stay open and hold its stock, an open refund would not be
sent. So first see that nothing is open, in the portal's *Query editor* (as under "Two-factor sign-in"):
```sql
SELECT Status, COUNT(*) AS Payments FROM Payments WHERE Status IN (1, 3, 5) GROUP BY Status; -- 1 not paid yet, 3 refund on its way, 5 refund refused
```
No rows: disable the three secrets and restart. A disabled secret is skipped, and `--enabled true` brings it back.
```powershell
'ClientId', 'ClientSecret', 'WebhookId' | ForEach-Object {
    az keyvault secret set-attributes --vault-name $kv --name "PayPalUs--$_" --enabled false --output none
}
az webapp restart -g rg-eshopmonolith -n $app
```
Rows: use the shop for a while. An unpaid order is settled after an hour, and refunds are sent again, but only while somebody uses the shop. A refused
refund (5) needs a person: the order's page in the admin area says what to do.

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
- A what-if or deployment **by hand** needs a key and an address in the environment (the parameter file reads them;
  without them it does not compile): "Preview a change before pushing" above. A **deployment** needs the real address,
  or the alert goes nowhere.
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
