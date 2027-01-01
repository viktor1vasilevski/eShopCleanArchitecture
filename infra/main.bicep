// eShopMonolith – one environment in one resource group.
// Deployed by azure-pipelines.yml with:
//   az deployment group create -g rg-eshopmonolith -f infra/main.bicep -p infra/main.dev.bicepparam
// Re-deploying is safe: Bicep is declarative, so unchanged resources are left as they are.
// Compared with eShopAzure: no Service Bus or Functions app – the web app sends the order e-mails itself from its
// outbox. Telemetry (Phase 9): OpenTelemetry → workspace-based Application Insights, signed in with the managed identity.

targetScope = 'resourceGroup'

@description('Short environment name, used in resource names and tags.')
@allowed(['dev', 'test', 'prod'])
param environmentName string

@description('Azure region for all resources. Defaults to the resource group\'s region.')
param location string = resourceGroup().location

@description('Region for Azure SQL. Can differ from `location` when a region restricts new SQL servers (West Europe does).')
param sqlLocation string = location

@description('Region for Azure OpenAI. Can differ from `location` when a region does not offer the embedding model as Global Standard.')
param openAiLocation string = location

@description('Chat model of the shopping assistant. Models retire about yearly: a replacement is a change here and a run of the quality check (docs/testing.md).')
param assistantModel string = 'gpt-6-luna'

@description('Version of `assistantModel`, as `az cognitiveservices account list-models` lists it.')
param assistantModelVersion string = '2026-09-22'

@description('App Service plan SKU. F1 = free (60 CPU min/day, no Always On); B1 = ~$13/month.')
@allowed(['F1', 'B1', 'B2', 'S1', 'P0v3'])
param appServicePlanSku string = 'F1'

@description('Display name of the Entra group that administers Azure SQL (the developer + the pipeline identity).')
param sqlAdminGroupName string

@description('Object ID of that Entra group.')
param sqlAdminGroupObjectId string

@description('Object ID of the developer: sets the Key Vault secret values (Key Vault Secrets Officer) and may browse the image blobs.')
param developerUserObjectId string

@description('The key a caller of /health/ready must send (X-Health-Key). The pipeline makes a new random one for every deployment and its smoke test sends it; nothing stores it (Phase 19).')
@secure()
@minLength(32)
param healthReadyKey string

@description('Who gets the e-mail when the shop fails. Personal data, so it is a secret variable of the pipeline and never in the repository (docs/azure-setup.md).')
@secure()
@minLength(3)
param alertEmail string

// ---------------------------------------------------------------------------------------------
// Naming: some names must be globally unique (they become DNS names), so add a short stable
// suffix derived from the resource group. Same RG + env => same names on every deployment.
// ---------------------------------------------------------------------------------------------
var suffix = take(uniqueString(resourceGroup().id, environmentName), 6)
var names = {
  identity: 'id-eshopmonolith-${environmentName}'
  plan: 'plan-eshopmonolith-${environmentName}'
  webApp: 'app-eshopmonolith-${environmentName}-${suffix}' // https://<name>.azurewebsites.net
  // A SQL server can't move regions, so its suffix includes sqlLocation (another region => another name).
  sqlServer: 'sql-eshopmonolith-${environmentName}-${take(uniqueString(resourceGroup().id, environmentName, sqlLocation), 6)}'
  sqlDatabase: 'sqldb-eshopmonolith-${environmentName}'
  keyVault: 'kv-eshopmono-${environmentName}-${suffix}' // max 24 chars
  storage: 'steshopmono${environmentName}${suffix}' // 3-24 lowercase letters/digits
  imagesContainer: 'product-images' // = BlobStorageOptions.ContainerName default
  emailService: 'ecs-eshopmonolith-${environmentName}-${suffix}'
  communicationService: 'acs-eshopmonolith-${environmentName}-${suffix}'
  logAnalytics: 'log-eshopmonolith-${environmentName}'
  appInsights: 'appi-eshopmonolith-${environmentName}'
  alertRecipients: 'ag-eshopmonolith-${environmentName}'
  failureAlert: 'alert-eshopmonolith-${environmentName}-failures'
  // Also its DNS name (<name>.openai.azure.com); the region is in the suffix, as for the SQL server.
  openAi: 'oai-eshopmonolith-${environmentName}-${take(uniqueString(resourceGroup().id, environmentName, openAiLocation), 6)}'
  embeddingDeployment: 'text-embedding-3-small' // = SemanticSearchOptions.Deployment default
  assistantDeployment: 'shopping-assistant' // named for its use, so a model change keeps the name
}
var tags = {
  project: 'eShopMonolith'
  environment: environmentName
}
var isFreeTier = appServicePlanSku == 'F1' // the only free SKU in @allowed above

// Built-in role definition IDs (the same in every tenant). The pipeline may assign ONLY these six
// (ABAC condition on its "Role Based Access Control Administrator" assignment – docs/azure-setup.md).
var roles = {
  keyVaultSecretsUser: '4633458b-17de-408a-b874-0445c86b69e6' // read secret values
  keyVaultSecretsOfficer: 'b86a8fe4-44ce-4948-aee5-eccb2c155cd7' // create/update/delete secrets
  storageBlobDataContributor: 'ba92f5b4-2d11-453d-a403-e96b0029c9fe' // read/write/delete blobs
  // The only built-in role that allows sending e-mail with an Entra token. Broad (it also manages the resource),
  // so it is assigned on the one Communication Services resource only.
  communicationAndEmailServiceOwner: '09976791-48a7-449e-bb21-39d1a415f350'
  // Send telemetry to Application Insights with an Entra token (its local, key-based auth is off).
  monitoringMetricsPublisher: '3913510d-42f4-4e42-8a64-420c390055eb'
  // Call the models of an Azure OpenAI account with an Entra token (its keys are off); no management rights.
  cognitiveServicesOpenAiUser: '5e0bd9bd-7b93-4f28-af87-19fc36ad61bd'
}

// ---------------------------------------------------------------------------------------------
// Managed identity (user-assigned): no password or secret exists. Its client ID is known here, so the
// pipeline can create the SQL user without Microsoft Graph lookups, and it survives a re-created web app.
// ---------------------------------------------------------------------------------------------
resource identity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: names.identity
  location: location
  tags: tags
}

// ---------------------------------------------------------------------------------------------
// App Service plan (the compute) + the web app running on it.
// ---------------------------------------------------------------------------------------------
resource plan 'Microsoft.Web/serverfarms@2024-04-01' = {
  name: names.plan
  location: location
  tags: tags
  kind: 'linux'
  sku: {
    name: appServicePlanSku
  }
  properties: {
    reserved: true // required for Linux plans
  }
}

resource webApp 'Microsoft.Web/sites@2024-04-01' = {
  name: names.webApp
  location: location
  tags: tags
  kind: 'app,linux'
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: {
      '${identity.id}': {}
    }
  }
  properties: {
    serverFarmId: plan.id
    httpsOnly: true
    // The app keeps no state in memory per user (no session); the auth/anti-forgery cookies can be read on any instance
    // because App Service stores the Data Protection keys in the shared /home folder. So no ARRAffinity cookie that
    // pins a browser to one instance.
    clientAffinityEnabled: false
    keyVaultReferenceIdentity: identity.id
    siteConfig: {
      linuxFxVersion: 'DOTNETCORE|10.0'
      alwaysOn: !isFreeTier // not available on F1 – the app sleeps when idle, so the outbox waits for the next request
      // App Service pings this path every minute; an instance that stays unhealthy leaves the load balancer and is
      // replaced after an hour. Liveness, not readiness: a paused SQL database must not make the platform restart a
      // healthy app. Only on paid tiers: F1 can enable it, but never replaces an instance (no scale-out), and the
      // ping every minute would keep the free app awake. (/health opens no connection, and since Phase 18 the background
      // work never wakes the database by itself, so on a paid tier with Always On the database can still pause.)
      healthCheckPath: isFreeTier ? null : '/health'
      minTlsVersion: '1.2'
      ftpsState: 'Disabled'
      http20Enabled: true
      // Only non-secret values. The secrets live in Key Vault and are read by the app at startup.
      appSettings: [
        {
          name: 'KeyVault__Uri' // "__" = ":" => KeyVault:Uri
          value: keyVault.properties.vaultUri
        }
        {
          name: 'AZURE_CLIENT_ID' // the app signs in as this managed identity (AzureCredentialExtensions)
          value: identity.properties.clientId
        }
        {
          // TLS ends at App Service's front end; the app gets plain HTTP plus X-Forwarded-For / -Proto. This makes
          // ASP.NET Core read them (client IP for the rate limits, https for HSTS and Secure cookies). App Service on
          // Linux sets it by itself today (measured in Phase 12: HSTS is sent); written here so the app does not depend
          // on an undocumented default. Never add UseForwardedHeaders in code as well: the header would be read twice,
          // and the second time the client's own (fake) value would win.
          name: 'ASPNETCORE_FORWARDEDHEADERS_ENABLED'
          value: 'true'
        }
        {
          // The platform asks a container that has just started for a page, until it answers. /health opens no database
          // connection; the home page does, and woke the paused database at every cold start (docs/architecture.md).
          name: 'WEBSITE_WARMUP_PATH'
          value: '/health'
        }
        {
          // That request comes over plain HTTP. With the port UseHttpsRedirection answers it with a redirect before any
          // page runs, whatever path the platform asks for; without it the request is let through.
          name: 'ASPNETCORE_HTTPS_PORT'
          value: '443'
        }
        {
          // Host filtering: a request for any other host name is refused (400). Add a custom domain here as well.
          name: 'AllowedHosts'
          value: '${names.webApp}.azurewebsites.net'
        }
        {
          // The links in account e-mails (confirm the address, reset the password) start with it. The same host as
          // AllowedHosts; change both for a custom domain.
          name: 'Shop__PublicBaseUrl'
          value: 'https://${names.webApp}.azurewebsites.net'
        }
        {
          // Only a caller with this key gets an answer from /health/ready (everybody else: 404, no database call). A
          // secret, but one that lives for one deployment only: the next deployment replaces it.
          name: 'Health__ReadyKey'
          value: healthReadyKey
        }
        {
          // The MCP endpoint (/mcp) and its OAuth authorization server. Not a secret: the only way in is a token the
          // admin approved after signing in with the second factor (Phase 25 removed the API key). 'false' = 404.
          name: 'Mcp__Enabled'
          value: 'true'
        }
        {
          name: 'BlobStorage__ServiceUri' // no key: the app signs in with its managed identity
          value: storage.properties.primaryEndpoints.blob
        }
        {
          name: 'BlobStorage__ContainerName'
          value: names.imagesContainer
        }
        {
          name: 'Email__Endpoint' // set => real e-mails through Azure Communication Services (managed identity)
          value: 'https://${communicationService.properties.hostName}'
        }
        {
          name: 'Email__SenderAddress'
          value: 'DoNotReply@${emailDomain.properties.mailFromSenderDomain}'
        }
        {
          // Only an address here (which resource, which endpoint): local auth is off, so sending needs the app's
          // Entra token as well. The standard name, read by the OpenTelemetry setup in Program.cs.
          name: 'APPLICATIONINSIGHTS_CONNECTION_STRING'
          value: appInsights.properties.ConnectionString
        }
        {
          name: 'SemanticSearch__Endpoint' // set => search by meaning (managed identity); not set => by name only
          value: openAi.properties.endpoint
        }
        {
          name: 'SemanticSearch__Deployment'
          value: embeddingDeployment.name
        }
        {
          name: 'ShoppingAssistant__Deployment' // set => customers get the assistant (same account and endpoint as the search)
          value: assistantDeployment.name
        }
      ]
      connectionStrings: [
        {
          // = ConnectionStrings:eShopMonolith. No password: the app signs in with its managed identity.
          name: 'eShopMonolith'
          type: 'SQLAzure'
          connectionString: 'Server=tcp:${sqlServer.properties.fullyQualifiedDomainName},1433;Database=${names.sqlDatabase};Authentication=Active Directory Default;User Id=${identity.properties.clientId};Encrypt=True;Connect Timeout=60'
        }
      ]
    }
  }
}

// No username/password (basic auth) publishing; deployments use Entra tokens.
resource webAppFtp 'Microsoft.Web/sites/basicPublishingCredentialsPolicies@2024-04-01' = {
  parent: webApp
  name: 'ftp'
  properties: {
    allow: false
  }
}

resource webAppScm 'Microsoft.Web/sites/basicPublishingCredentialsPolicies@2024-04-01' = {
  parent: webApp
  name: 'scm'
  properties: {
    allow: false
  }
}

// ---------------------------------------------------------------------------------------------
// Azure SQL: the logical server costs nothing; the database uses the free serverless offer.
// Entra-only: SQL logins with passwords are disabled entirely.
// ---------------------------------------------------------------------------------------------
resource sqlServer 'Microsoft.Sql/servers@2023-08-01' = {
  name: names.sqlServer
  location: sqlLocation
  tags: tags
  properties: {
    minimalTlsVersion: '1.2'
    publicNetworkAccess: 'Enabled' // still protected by the firewall + Entra-only auth
    administrators: {
      administratorType: 'ActiveDirectory'
      principalType: 'Group'
      login: sqlAdminGroupName
      sid: sqlAdminGroupObjectId
      tenantId: tenant().tenantId
      azureADOnlyAuthentication: true
    }
  }
}

// 0.0.0.0 - 0.0.0.0 = "Allow Azure services": App Service and Microsoft-hosted pipeline agents may reach the
// endpoint. Careful, this is broader than it sounds: it lets in traffic from ANY Azure resource, also from other
// customers' subscriptions and tenants – not only ours. What protects the database is Entra-only authentication
// (no SQL logins, no passwords), not this rule. The tight alternative (private endpoint + VNet integration) needs a
// paid App Service plan; addresses of other machines are blocked.
resource sqlAllowAzureServices 'Microsoft.Sql/servers/firewallRules@2023-08-01' = {
  parent: sqlServer
  name: 'AllowAllWindowsAzureIps'
  properties: {
    startIpAddress: '0.0.0.0'
    endIpAddress: '0.0.0.0'
  }
}

resource sqlDatabase 'Microsoft.Sql/servers/databases@2023-08-01' = {
  parent: sqlServer
  name: names.sqlDatabase
  location: sqlLocation
  tags: tags
  sku: {
    name: 'GP_S_Gen5' // General Purpose, Serverless
    tier: 'GeneralPurpose'
    family: 'Gen5'
    capacity: 1
  }
  properties: {
    useFreeLimit: true // free offer: 100,000 vCore-seconds + 32 GB per month
    freeLimitExhaustionBehavior: 'AutoPause' // pause until next month once the free monthly amount is used up: never billed
    // With freeLimitExhaustionBehavior 'AutoPause' Azure accepts only the defaults for auto-pause delay (60 min),
    // min capacity (0.5 vCore) and max size (32 GB), so autoPauseDelay, minCapacity and maxSizeBytes are not set.
    // The app never wakes the database by itself (Phase 18).
    requestedBackupStorageRedundancy: 'Local'
    zoneRedundant: false
  }
}

// ---------------------------------------------------------------------------------------------
// Key Vault (RBAC model). Holds Seed--Admin--Email and Seed--Admin--Password, set by the developer. (Mcp--ApiKey and
// Mcp--AdminUserEmail of Phase 11 are no longer used since Phase 25; delete them if they are still there.)
// ---------------------------------------------------------------------------------------------
resource keyVault 'Microsoft.KeyVault/vaults@2023-07-01' = {
  name: names.keyVault
  location: location
  tags: tags
  properties: {
    tenantId: tenant().tenantId
    sku: {
      family: 'A'
      name: 'standard'
    }
    enableRbacAuthorization: true
    enableSoftDelete: true
    softDeleteRetentionInDays: 7
    publicNetworkAccess: 'Enabled'
  }
}

// The app may READ secrets (nothing else).
resource kvSecretsUserForApp 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: keyVault
  name: guid(keyVault.id, identity.id, roles.keyVaultSecretsUser)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.keyVaultSecretsUser)
    principalId: identity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

// The developer may SET secret values (the pipeline never sees them).
resource kvSecretsOfficerForDeveloper 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: keyVault
  name: guid(keyVault.id, developerUserObjectId, roles.keyVaultSecretsOfficer)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.keyVaultSecretsOfficer)
    principalId: developerUserObjectId
    principalType: 'User'
  }
}

// ---------------------------------------------------------------------------------------------
// Storage for product images. Private, no account keys at all: every request carries an Entra token.
// Browsers get the images through the app (/images/products/...), not from storage directly.
// ---------------------------------------------------------------------------------------------
resource storage 'Microsoft.Storage/storageAccounts@2023-05-01' = {
  name: names.storage
  location: location
  tags: tags
  kind: 'StorageV2'
  sku: {
    name: 'Standard_LRS'
  }
  properties: {
    accessTier: 'Hot'
    minimumTlsVersion: 'TLS1_2'
    supportsHttpsTrafficOnly: true
    allowBlobPublicAccess: false
    allowSharedKeyAccess: false
    defaultToOAuthAuthentication: true
    publicNetworkAccess: 'Enabled'
  }
}

resource blobService 'Microsoft.Storage/storageAccounts/blobServices@2023-05-01' = {
  parent: storage
  name: 'default'
}

resource imagesContainer 'Microsoft.Storage/storageAccounts/blobServices/containers@2023-05-01' = {
  parent: blobService
  name: names.imagesContainer
  properties: {
    publicAccess: 'None'
  }
}

// An image chosen on the product form waits under temp/ until the product is saved (ProductImageFiles.StagingPrefix).
// The ones never saved are deleted by the storage itself: no code, no job, no charge. The rule runs once a day.
resource imagesLifecycle 'Microsoft.Storage/storageAccounts/managementPolicies@2023-05-01' = {
  parent: storage
  name: 'default'
  properties: {
    policy: {
      rules: [
        {
          name: 'delete-unsaved-product-images'
          enabled: true
          type: 'Lifecycle'
          definition: {
            filters: {
              blobTypes: [ 'blockBlob' ]
              prefixMatch: [ '${names.imagesContainer}/temp/' ]
            }
            actions: {
              baseBlob: {
                delete: { daysAfterModificationGreaterThan: 1 }
              }
            }
          }
        }
      ]
    }
  }
}

// The app may read, write and delete blobs in the images container only.
resource blobContributorForApp 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: imagesContainer
  name: guid(imagesContainer.id, identity.id, roles.storageBlobDataContributor)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.storageBlobDataContributor)
    principalId: identity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

// The developer may browse the images in the portal (without keys even the owner needs a data role).
resource blobContributorForDeveloper 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: storage
  name: guid(storage.id, developerUserObjectId, roles.storageBlobDataContributor)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.storageBlobDataContributor)
    principalId: developerUserObjectId
    principalType: 'User'
  }
}

// ---------------------------------------------------------------------------------------------
// E-mail: Communication Services sends, the Email Communication Service owns the sender domain.
// Azure-managed domain (<guid>.azurecomm.net): no DNS setup, low limits, may land in spam. Data stays in Europe.
// ---------------------------------------------------------------------------------------------
resource emailService 'Microsoft.Communication/emailServices@2023-04-01' = {
  name: names.emailService
  location: 'global'
  tags: tags
  properties: {
    dataLocation: 'Europe'
  }
}

resource emailDomain 'Microsoft.Communication/emailServices/domains@2023-04-01' = {
  parent: emailService
  name: 'AzureManagedDomain'
  location: 'global'
  tags: tags
  properties: {
    domainManagement: 'AzureManaged'
    userEngagementTracking: 'Disabled'
  }
}

resource communicationService 'Microsoft.Communication/communicationServices@2023-04-01' = {
  name: names.communicationService
  location: 'global'
  tags: tags
  properties: {
    dataLocation: 'Europe'
    linkedDomains: [
      emailDomain.id
    ]
  }
}

// The app may send e-mail through this one Communication Services resource.
resource emailSenderForApp 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: communicationService
  name: guid(communicationService.id, identity.id, roles.communicationAndEmailServiceOwner)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.communicationAndEmailServiceOwner)
    principalId: identity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

// ---------------------------------------------------------------------------------------------
// Telemetry: Log Analytics stores it, Application Insights is the view on it (workspace-based).
// Billed per GB ingested; the daily cap keeps dev within the free monthly amount (5 GB per billing account).
// When the cap is reached, ingestion stops until the next day – acceptable for dev, never for prod.
// ---------------------------------------------------------------------------------------------
resource logAnalytics 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: names.logAnalytics
  location: location
  tags: tags
  properties: {
    sku: {
      name: 'PerGB2018' // pay-as-you-go
    }
    retentionInDays: 30 // included in the price
    workspaceCapping: {
      dailyQuotaGb: json('0.1') // ~3 GB/month at most
    }
  }
}

resource appInsights 'Microsoft.Insights/components@2020-02-02' = {
  name: names.appInsights
  location: location
  tags: tags
  kind: 'web'
  properties: {
    Application_Type: 'web'
    WorkspaceResourceId: logAnalytics.id
    IngestionMode: 'LogAnalytics'
    DisableLocalAuth: true // no instrumentation-key-only ingestion: an Entra token is required
  }
}

// The app may publish telemetry to this one Application Insights resource.
resource telemetryPublisherForApp 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: appInsights
  name: guid(appInsights.id, identity.id, roles.monitoringMetricsPublisher)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.monitoringMetricsPublisher)
    principalId: identity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

// ---------------------------------------------------------------------------------------------
// The failure alert (Phase 43): one e-mail a day if a customer got an error or the shop gave up on something. Not "any
// error": EF Core logs one whenever the paused database is woken, almost every day. One rule ≈ $0.50 a month.
// ---------------------------------------------------------------------------------------------
resource alertRecipients 'Microsoft.Insights/actionGroups@2023-01-01' = {
  name: names.alertRecipients
  location: 'global'
  tags: tags
  properties: {
    enabled: true
    groupShortName: 'eShop'
    emailReceivers: [
      {
        name: 'owner'
        emailAddress: alertEmail
        useCommonAlertSchema: true
      }
    ]
  }
}

resource failureAlert 'Microsoft.Insights/scheduledQueryRules@2023-12-01' = {
  name: names.failureAlert
  location: location
  tags: tags
  kind: 'LogAlert'
  properties: {
    displayName: 'eShopMonolith (${environmentName}): the shop failed'
    description: 'A customer got an error, or the shop gave up on something, in the last 24 hours. What to do: docs/troubleshooting.md.'
    severity: 2
    enabled: true
    scopes: [
      logAnalytics.id
    ]
    // Dev has one user, so once a day is enough. A shop with customers: PT5M or PT15M here and in windowSize and the query.
    evaluationFrequency: 'P1D'
    windowSize: 'P1D'
    // Two days are read, but only what arrived in the last one counts: telemetry comes minutes late, and by its own time
    // it would fall between two days.
    overrideQueryTimeRange: 'P2D'
    autoMitigate: false // no "resolved" e-mail; Azure does not support it for a daily rule
    criteria: {
      allOf: [
        {
          query: '''
            union
              (AppRequests
                | where toint(ResultCode) >= 500
                | extend What = strcat(ResultCode, " ", Name)),
              (union AppExceptions, AppTraces
                | where SeverityLevel >= 3 and tostring(Properties.CategoryName) startswith "eShopMonolith"
                | extend What = tostring(Properties.CategoryName))
            | where ingestion_time() > ago(1d)
            | summarize Failures = count() by What
          '''
          metricMeasureColumn: 'Failures'
          timeAggregation: 'Total'
          operator: 'GreaterThan'
          threshold: 0
          failingPeriods: {
            numberOfEvaluationPeriods: 1
            minFailingPeriodsToAlert: 1
          }
        }
      ]
    }
    actions: {
      actionGroups: [
        alertRecipients.id
      ]
    }
  }
}

// ---------------------------------------------------------------------------------------------
// Search by meaning (Phase 41): an embedding model in Azure OpenAI. The account has no monthly fee; tokens are billed
// (text-embedding-3-small ≈ $0.022 per million). Keys are off: only Entra tokens (the app's identity, your az login).
// ---------------------------------------------------------------------------------------------
resource openAi 'Microsoft.CognitiveServices/accounts@2024-10-01' = {
  name: names.openAi
  location: openAiLocation
  tags: tags
  kind: 'OpenAI'
  sku: {
    name: 'S0' // pay per token, the only SKU
  }
  properties: {
    customSubDomainName: names.openAi // required for Entra sign-in
    disableLocalAuth: true
    publicNetworkAccess: 'Enabled'
  }
}

resource embeddingDeployment 'Microsoft.CognitiveServices/accounts/deployments@2024-10-01' = {
  parent: openAi
  name: names.embeddingDeployment
  sku: {
    name: 'GlobalStandard'
    // Thousands of tokens per minute. Also the cost ceiling: past it the model answers 429 and the shop searches by
    // name; 10K tokens a minute around the clock would be about $0.30 a day.
    capacity: 10
  }
  properties: {
    model: {
      format: 'OpenAI'
      name: 'text-embedding-3-small'
      version: '1'
    }
  }
}

// Shopping assistant (Phase 42): a chat model in the same account, so the same role and no keys. gpt-6-luna costs
// $0.10 / $0.50 per million input / output tokens.
resource assistantDeployment 'Microsoft.CognitiveServices/accounts/deployments@2024-10-01' = {
  parent: openAi
  name: names.assistantDeployment
  // Azure refuses two deployment changes on one account at the same time.
  dependsOn: [embeddingDeployment]
  sku: {
    name: 'GlobalStandard'
    // Also the cost ceiling: 10K tokens a minute around the clock would be about $2 a day.
    capacity: 10
  }
  properties: {
    model: {
      format: 'OpenAI'
      name: assistantModel
      version: assistantModelVersion
    }
    // When this version retires, Azure moves the deployment to the current one instead of switching it off.
    versionUpgradeOption: 'OnceCurrentVersionExpired'
  }
}

resource openAiUserForApp 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: openAi
  name: guid(openAi.id, identity.id, roles.cognitiveServicesOpenAiUser)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.cognitiveServicesOpenAiUser)
    principalId: identity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

// The developer may run the app and the search quality check against the model (az login).
resource openAiUserForDeveloper 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: openAi
  name: guid(openAi.id, developerUserObjectId, roles.cognitiveServicesOpenAiUser)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.cognitiveServicesOpenAiUser)
    principalId: developerUserObjectId
    principalType: 'User'
  }
}

// Read by the pipeline's later steps (migrations, SQL user, app deploy).
output webAppName string = webApp.name
output webAppHostName string = webApp.properties.defaultHostName
output sqlServerFqdn string = sqlServer.properties.fullyQualifiedDomainName
output sqlDatabaseName string = sqlDatabase.name
output identityName string = identity.name
output identityClientId string = identity.properties.clientId
output keyVaultName string = keyVault.name
output storageAccountName string = storage.name
output openAiEndpoint string = openAi.properties.endpoint
