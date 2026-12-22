// Parameters for the dev environment. Object IDs are identifiers, not secrets.
using 'main.bicep'

param environmentName = 'dev'
param location = 'westeurope'
// West Europe refuses new Azure SQL servers (RegionDoesNotAllowProvisioning), so SQL lives next door.
param sqlLocation = 'germanywestcentral'
param appServicePlanSku = 'F1'

// Entra group "sg-eshopmonolith-sql-admins": members = the developer + the pipeline's service principal.
param sqlAdminGroupName = 'sg-eshopmonolith-sql-admins'
param sqlAdminGroupObjectId = '4b2ae1f9-5260-40f5-ae69-11b4eba4fb4f'

// The developer's Entra user (sets the Key Vault secret values by hand).
param developerUserObjectId = '20d65f70-96c3-4162-a38c-497034beeddd'

// Made by the pipeline for every deployment (random, never stored) and passed in through this environment variable.
// No default: without the variable the file does not compile, so nothing can ever be deployed with an open probe.
// By hand (what-if): $env:HEALTH_READY_KEY = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
param healthReadyKey = readEnvironmentVariable('HEALTH_READY_KEY')

// The secret pipeline variable alertEmail. No default, for the same reason: an alert that nobody gets is worse than none.
// By hand (what-if), any address will do: $env:ALERT_EMAIL = 'alerts@example.com'
param alertEmail = readEnvironmentVariable('ALERT_EMAIL')
