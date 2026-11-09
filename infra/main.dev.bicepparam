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
