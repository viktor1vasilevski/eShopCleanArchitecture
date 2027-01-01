# Configuration

Every setting the app reads, its default, and who sets it. Settings are bound to options classes
(`Infrastructure/Options`, `Web/Options`) and validated at start-up where a wrong value would break something later.
In Azure a `:` is written `__` in an app setting (`Mcp__Enabled`) and `--` in a Key Vault secret name
(`Seed--Admin--Email`).

**Sources, by environment**
| Environment | Where values come from |
|---|---|
| Development | `appsettings.json` + `appsettings.Development.json` + **User Secrets** (the seed admin) |
| Testing (integration tests) | `EShopWebApplicationFactory` (`UseSetting`): containers' connection strings, a random admin, short background intervals |
| Production (Azure) | `appsettings.json` + Bicep app settings (`infra/main.bicep`) + Key Vault (`KeyVault:Uri`) |

## Settings
| Setting | Default | Development | Azure (who sets it) | Secret? |
|---|---|---|---|---|
| `ConnectionStrings:eShopMonolith` | – (required) | local SQL Server, Windows auth | Bicep: Entra auth with the managed identity | no (no password in it) |
| `BlobStorage:ConnectionString` | – | `UseDevelopmentStorage=true` (Azurite) | – | no locally |
| `BlobStorage:ServiceUri` | – | – | Bicep (managed identity, no key) | no |
| `BlobStorage:ContainerName` | `product-images` | default | Bicep | no |
| `Email:Endpoint` | – (not set = log-only sender) | not set | Bicep (Communication Services) | no |
| `Email:SenderAddress` | – | – | Bicep (`DoNotReply@…azurecomm.net`) | no |
| `Seed:Admin:Email`, `Seed:Admin:Password` | – (missing = warning, no admin) | **User Secrets** | **Key Vault**, by hand | **yes** |
| `KeyVault:Uri` | – (not set = no Key Vault) | – | Bicep | no |
| `AZURE_CLIENT_ID` | – | – (`DefaultAzureCredential`) | Bicep (the managed identity) | no |
| `Shop:PublicBaseUrl` | – (required for e-mail links and MCP) | `http://localhost:5214` | Bicep | no |
| `Shop:TimeZone` | `Europe/Skopje` | default | default | no |
| `Mcp:Enabled` | `false` | `true` | Bicep `true` | no |
| `ProductImages:AllowedHosts` | `loremflickr.com`, `live.staticflickr.com`, `picsum.photos`, `fastly.picsum.photos` | default | default | no |
| `ProductImages:Timeout` / `MaxRedirects` | 15 s / 5 | default | default | no |
| `SemanticSearch:Endpoint` | – (not set = search by name only) | not set; to try the model: User Secrets + `az login` | Bicep (Azure OpenAI, managed identity) | no |
| `SemanticSearch:Deployment` | `text-embedding-3-small` | default | Bicep | no |
| `SemanticSearch:MaxDistance` | 0.70 (cosine distance, measured – `docs/testing.md`) | default | default | no |
| `ShoppingAssistant:Deployment` | – (not set = no assistant; also needs `SemanticSearch:Endpoint`) | not set; to try it: User Secrets + `az login` | Bicep (`shopping-assistant`) | no |
| `ShoppingAssistant:DailyMessageLimit` | 20 per customer and UTC day | default | default | no |
| `Payments:HoldTime` | 1 h | default | default | no |
| `PayPalUs:ClientId`, `PayPalUs:ClientSecret` | – (not set = payment on delivery only) | **User Secrets**, for PayPal's sandbox | **Key Vault**, by hand | **yes** |
| `PayPalUs:WebhookId` | – (not set = `/webhooks/paypal` is a 404) | not set: PayPal cannot reach it | **Key Vault**, by hand | no, but it belongs to the two keys |
| `Health:ReadyKey` | – (not set = `/health/ready` open) | not set | Bicep, new per deployment | short-lived |
| `RateLimiting:AuthPermitLimit` | 10 / min per IP | default | default | no |
| `RateLimiting:ReviewPermitLimit` | 10 / min per customer | default | default | no |
| `RateLimiting:OrderPermitLimit` | 10 / min per customer | default | default | no |
| `RateLimiting:McpPermitLimit` | 60 / min per IP | default | default | no |
| `RateLimiting:AssistantPermitLimit` | 6 / min per customer | default | default | no |
| `RateLimiting:SearchPermitLimit` | 30 / min per customer, not signed in: per IP | default | default | no |
| `RateLimiting:WebhookPermitLimit` | 60 / min per IP | default | default | no |
| `BackgroundWork:CheckInterval` | 30 s | default | default | no |
| `BackgroundWork:SweepInterval` | 5 min | default | default | no |
| `BackgroundWork:ActivityWindow` | 5 min | default | default | no |
| `BackgroundWork:FailureRetryDelay` | 1 min | default | default | no |
| `BackgroundWork:MaxFailureRetryDelay` | 1 h | default | default | no |
| `Outbox:SentRetention` / `FailedRetention` | 30 days / 90 days | default | default | no |
| `Outbox:RetentionInterval` | 1 h | default | default | no |
| `AuditTrail:Retention` / `CleanupInterval` | 365 days / 1 day | default | default | no |
| `Observability:SamplingRatio` | 1.0 | default | default | no |
| `APPLICATIONINSIGHTS_CONNECTION_STRING` | – (not set = no Azure Monitor export) | – | Bicep (an address only; local auth is off) | no |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | – (not set = no OTLP export) | launch profile `http + telemetry` | – | no |
| `ASPNETCORE_FORWARDEDHEADERS_ENABLED` | `false` | – | Bicep `true` | no |
| `ASPNETCORE_HTTPS_PORT` | – (plain HTTP is let through) | – | Bicep `443` (redirected) | no |
| `WEBSITE_WARMUP_PATH` (read by App Service, not by the app) | – | – | Bicep `/health` | no |
| `AllowedHosts` | `*` | `*` | Bicep: the app's host name | no |
| `Logging:LogLevel:*` | `appsettings.json`: EF Core commands and `OpenIddict` at *Warning* | same | same | no |

`BackgroundWork:CheckInterval` must not be longer than `ActivityWindow` (checked at start-up).

`ProductImages:AllowedHosts` (Phase 33, [ADR 0015](adr/0015-downloads-only-from-allowed-hosts.md)): exact host names,
checked at start-up (no wildcards, ports or IP addresses). A list set in configuration **replaces** the default one –
in Azure as `ProductImages__AllowedHosts__0`, `__1`, … in `infra/main.bicep`.

`SemanticSearch` (Phase 41, [ADR 0017](adr/0017-search-by-meaning-in-the-database.md)): with an endpoint, the shop's
search also finds products by meaning, and the background sweep keeps their vectors up to date. `MaxDistance` is
between 0 and 2 (checked at start-up); a lower value returns fewer, closer products. Change it only after running the
search quality check ([`testing.md`](testing.md#search-quality-check)). To try the real model locally, after the Azure
resource exists:
```powershell
dotnet user-secrets set "SemanticSearch:Endpoint" "https://<oai-name>.openai.azure.com/" --project src/eShopMonolith.Web
az login   # your account has the role "Cognitive Services OpenAI User" on the account (Bicep)
```

`ShoppingAssistant` (Phase 42, [ADR 0018](adr/0018-shopping-assistant.md)): a chat model in the same Azure OpenAI
account, so it uses `SemanticSearch:Endpoint` and the same sign-in. With both set, signed-in customers get the
assistant's side panel; without, the shop does not offer it. `DailyMessageLimit` is at least 1 (checked at start-up);
a message the assistant could not answer is given back. Locally, after the search works:
```powershell
dotnet user-secrets set "ShoppingAssistant:Deployment" "shopping-assistant" --project src/eShopMonolith.Web
```
Locally the app signs in as you (Visual Studio, then `az login`); managed identity is skipped on purpose, because the
probe for it on a developer machine would end the chain before your sign-in is tried.

**401 from Azure OpenAI locally** (the assistant says it is not available, the log shows `401 (Unauthorized)`): the
token is for the wrong tenant. It happens when Visual Studio is signed in with a personal Microsoft account, which
belongs to more than one directory. A missing role would be 403. Name the subscription's tenant once, then close Visual
Studio completely and open it again:
```powershell
[Environment]::SetEnvironmentVariable("AZURE_TENANT_ID", (az account show --query tenantId -o tsv), "User")
```

`Payments` and `PayPalUs` (Phase 47, [ADR 0019](adr/0019-online-payment-behind-a-port.md)): `HoldTime` is how long an unpaid
order keeps its stock. It must be shorter than the 3 hours PayPal gives to take the money. The two keys belong to the sandbox
seller and are set together; one without the other, or a webhook id without the keys, stops the start. How to get them:
[README](../README.md#online-payment-with-paypals-sandbox-optional); in Azure:
[`azure-setup.md`](azure-setup.md#paypal-phase-48). The sandbox address is a constant in the code
(`PayPalSandbox`), not a setting. `dotnet user-secrets list` prints the keys: do not run it where somebody or something can
read along.

## Rules
- **No secret in a file in the repo**, no default password. A missing seed admin is a warning, never a fallback.
- **A new setting**: an options class with a `SectionName`, defaults in the class, validation where a wrong value would
  break something, a row in this table – and in `infra/main.bicep` if Azure needs a non-default value.
- **Bicep owns the app settings in Azure**: change them there, not in the portal ([`deployment.md`](deployment.md)).
