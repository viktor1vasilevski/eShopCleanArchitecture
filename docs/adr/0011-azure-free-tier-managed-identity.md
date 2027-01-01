# 0011 – Azure free tier, managed identity, everything through Bicep and the pipeline

**Status:** Accepted, Phase 8; database idle cost in Phase 18; readiness key and Bicep lint in Phase 19.

## Context
A learning project that must run in Azure for (almost) nothing, without secrets to rotate or leak, and reproducibly.

## Decision
- **Resources**: App Service plan F1 (Linux), Azure SQL serverless on the free offer, Storage (product images), Key
  Vault, Communication Services (e-mail), Application Insights with a 0.1 GB daily cap. No Service Bus, no Functions.
- **No keys or passwords**: one user-assigned managed identity for SQL (Entra-only), Blob Storage (shared keys off),
  Key Vault, e-mail and telemetry (local auth off). The pipeline signs in with workload identity federation. The only
  secrets – the first admin's e-mail and password – are set by hand in Key Vault.
- **Everything through Bicep and the pipeline** (`infra/main.bicep`, `azure-pipelines.yml`). Only the bootstrap (resource
  group, SQL admin group, service connection, environment, branch policies) is manual and documented.
- The app does not wake the database by itself ([0008](0008-signal-driven-background-work.md)), and neither does the
  platform's own request at a cold start (two app settings, since Phase 53); a docs-only push does not deploy; `/health/ready` needs a per-deployment key, so an open probe cannot keep the database awake.

## Consequences
- Expected cost: 0 to a few cents a month; a 10 USD budget alert as a safety net.
- F1 sleeps when idle: cold starts, no Always On, no health-check-based replacement, no deployment slots – so rollback
  is roll-forward ([`deployment.md`](../deployment.md)).
- Past the free database amount it was billed (`BillOverUsage`). Since 2026-11-23 the database is recreated with
  `AutoPause`: past the free amount it pauses until the next month and is never billed (Azure then allows only the
  default auto-pause delay, min capacity and max size).
- A new Azure role needs the condition on the pipeline's role-assignment permission widened by hand.

## Alternatives
- **Connection strings with passwords / storage keys** – secrets to protect and rotate.
- **Portal-made resources** – not reproducible.
- **B1 + Always On** – about 13 USD/month for nothing this project needs yet.

## Links
[`azure-setup.md`](../azure-setup.md), [`deployment.md`](../deployment.md), [`08-azure.md`](../prompts/08-azure.md),
[`18-database-idle-cost.md`](../prompts/18-database-idle-cost.md), [`19-readiness-key-bicep-check.md`](../prompts/19-readiness-key-bicep-check.md).
