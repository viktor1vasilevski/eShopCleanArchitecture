# Phase 8 – Azure (dev environment)

Read [`docs/OVERVIEW.md`](../OVERVIEW.md) (decision 4) first. Phases 1–7 run locally. This phase puts the same app on
Azure, the way eShopAzure is hosted – but with fewer resources, because the plain monolith needs no Service Bus and
no Functions app.

## Goal
The shop runs in Azure at its App Service URL: admin login with credentials from **Key Vault**, catalog, images in
**Blob Storage**, reviews, orders, discounts and real order e-mails (**Azure Communication Services**). Everything is
created by **Bicep through the pipeline**; no keys or passwords anywhere (managed identity + Entra auth).

## Costs (checked 2026-11-09 against the existing subscription – confirm on the pricing pages)
| Resource | Tier | Cost |
|---|---|---|
| Resource group `rg-eshopmonolith`, user-assigned identity | – | free |
| App Service plan (Linux) + App Service | **F1** (60 CPU min/day, no Always On) | free – the subscription already has two F1 Linux plans in West Europe, so another one is allowed |
| Azure SQL logical server + serverless database | **free offer** (100k vCore-s + 32 GB/month, auto-pause at the limit – *changed later: past the limit it is billed, see `azure-setup.md` and Phase 18*) | free – one of the subscription's free databases is used by eShopAzure, more are allowed |
| Key Vault (Standard, RBAC) | – | ~0.03 USD per 10k operations → cents |
| Storage Account (StorageV2, Standard LRS, Hot) + container `product-images` | – | cents per month |
| Email Communication Service + Azure-managed domain + Communication Services | pay per use | ~0.00025 USD per e-mail → cents |
| **Not needed** (eShopAzure has them): Service Bus, Functions app, Application Insights | – | – |

Expected total: **0 to a few cents per month**. Deleting the resource group removes everything.

## Decisions (proposed – the owner confirms)
| # | Question | Proposal | Why |
|---|---|---|---|
| 1 | Where | New resource group **`rg-eshopmonolith`** in West Europe; Azure SQL in **Germany West Central** (West Europe refused new SQL servers for eShopAzure). Same subscription as eShopAzure. | Separate from eShopAzure: can be deleted on its own. |
| 2 | Infrastructure as code | `infra/main.bicep` + `infra/main.dev.bicepparam`, adapted from eShopAzure without Service Bus / Functions / App Insights. | Same way of working (decision 5); nothing created by hand except the one-time bootstrap. |
| 3 | Identity | One **user-assigned** managed identity for the web app: Key Vault Secrets User, Storage Blob Data Contributor (container), Communication and Email Service Owner (ACS), contained user in Azure SQL (`db_datareader`, `db_datawriter`). | Known client id at deploy time; no keys. |
| 4 | Database | Entra-only auth (`Authentication=Active Directory Default`); admin = a new Entra group `sg-eshopmonolith-sql-admins` (you + the pipeline). **One** EF migration bundle (one context) applied by the pipeline; the app never migrates on startup outside Development. | Plain monolith: one bundle instead of four. |
| 5 | Secrets | Key Vault holds `Seed--Admin--Email` and `Seed--Admin--Password` – **you** set the values once after the first deployment. The app reads Key Vault only when `KeyVault:Uri` is set (Azure). | No secret in the repo, the pipeline or App Service settings. |
| 6 | App changes | Key Vault configuration provider; outside Development: seed roles + admin on startup (idempotent), no migrations; settings `BlobStorage:ServiceUri`, `Email:Endpoint`, `Email:SenderAddress` from Bicep outputs. | Code was cloud-ready since Phase 1; only wiring is left. |
| 7 | Pipeline | New stage **`Deploy_Dev`** after `Build` (push to `main` only): Bicep → migration bundle → SQL access for the app identity → deploy the app → smoke test `/health`. Service connection with **workload identity federation**. | Same flow as eShopAzure, minus the Functions steps. |
| 8 | Real e-mails | Yes, with an Azure-managed domain (`DoNotReply@<guid>.azurecomm.net`). May land in spam, low quotas. | The outbox (Phase 7) is ready; this switches the sender from log-only to ACS. |

## One-time bootstrap (you, in your own PowerShell window – prepared commands go into `docs/azure-setup.md`)
1. `az group create -n rg-eshopmonolith -l westeurope`.
2. Entra group `sg-eshopmonolith-sql-admins` with you as a member.
3. Service connection **`sc-eshopmonolith-dev`** (Azure Resource Manager, workload identity federation, scoped to
   `rg-eshopmonolith`) in Azure DevOps project `E`.
4. Its service principal: member of the SQL admin group + *Role Based Access Control Administrator* on the resource
   group, limited by an ABAC condition to the four roles above.
5. After the first green deployment: set the two Key Vault secrets and restart the app.
(`Microsoft.Communication` is already registered on the subscription for eShopAzure.)

## Build
1. `infra/main.bicep`, `infra/main.dev.bicepparam`, `scripts/grant-sql-access.cs` (adapted from eShopAzure).
2. App: Key Vault provider, startup seeding outside Development, `appsettings` stays secret-free.
3. `azure-pipelines.yml`: package the web app, build the EF bundle, stage `Deploy_Dev`.
4. `docs/azure-setup.md`: bootstrap commands, costs, how to delete the environment.
5. Verify: `az deployment group what-if` before the first push; after deployment `/health/ready` healthy, admin login,
   an order e-mail arrives.

## Out of scope
Custom domain, a staging slot, App Insights, scaling above F1, a production environment.

## Done when
The pipeline deploys on every push to `main`; the Azure URL serves the shop; admin login works with the Key Vault
secrets; images upload; an order sends a real e-mail; no keys or passwords anywhere; costs stay at cents.

## Status
- 2026-11-09: plan written and **approved**; the owner asked to go step by step.
- Step 1 done: resource group `rg-eshopmonolith` (West Europe) created by the assistant (agreed with the owner;
  the only resource not created by Bicep, because the pipeline's permissions are scoped to it).
- Step 2 done (owner): Entra group `sg-eshopmonolith-sql-admins` (`4b2ae1f9-5260-40f5-ae69-11b4eba4fb4f`), owner is a member.
- Step 3 done (owner): service connection `sc-eshopmonolith-dev` (workload identity federation); service principal
  `00d663ad-4379-4243-b975-caac54e9ef24` (app id `f1442780-…`) with Contributor on `rg-eshopmonolith`.
- Step 4 done (owner): the service principal is a member of the SQL admin group; *Role Based Access Control
  Administrator* on `rg-eshopmonolith` with an ABAC condition limited to Key Vault Secrets User, Key Vault Secrets
  Officer, Storage Blob Data Contributor and Communication and Email Service Owner (created with `az rest`, because
  `az role assignment create --condition` failed in Windows PowerShell 5.1 – quoting).
- 2026-11-09: build done (assistant). `infra/main.bicep` + `infra/main.dev.bicepparam`, `scripts/grant-sql-access.cs`,
  Key Vault provider + startup seeding in `Production`, pipeline stages `Build` + `Deploy_Dev`, `docs/azure-setup.md`,
  README. Build 0 warnings; Domain 99, Application 80, integration 76 tests green (integration twice); the migration
  bundle builds locally; `what-if`: 20 resources to create, nothing changed or deleted.
- 2026-11-09: pushed. Run #274 failed validation: the environment `eshopmonolith-dev` did not exist (it is not
  created automatically) → the owner created it in Azure DevOps and permitted the environment + service connection.
  Run #275 **green**: 20 resources created, migrations applied, app deployed; `/health` and `/health/ready` healthy.
- 2026-11-09: owner set `Seed--Admin--Email` / `Seed--Admin--Password` in `kv-eshopmono-dev-jwrl7r` (an earlier
  soft-deleted secret had to be recovered first), app restarted → **admin login works** in Azure.
- 2026-11-09: owner checked in Azure: image upload works (Blob Storage, managed identity) and the order e-mails
  arrive (Azure Communication Services). **Phase done.**

### Differences from the plan
| What | Why |
|---|---|
| Startup seeding runs only in `Production` (App Service's default), not in every non-Development environment | The integration tests run as `Testing` and migrate + seed themselves; seeding before their migrations would only log a critical error. |
| Storage Blob Data Contributor for the app is scoped to the `product-images` **container**, not the account | Least privilege; the app touches no other container. |
| No new automated tests | The changes are wiring (configuration provider, Bicep, pipeline); the existing suites prove nothing broke, and the first deployment + smoke test verify the Azure part. |
