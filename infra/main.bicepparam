using './main.bicep'

param appName = 'entra-mcp-dotnet'
param containerImage = 'myregistry.azurecr.io/entra-mcp-dotnet-starter:0.1.0'
param entraTenantId = '00000000-0000-0000-0000-000000000000'
param entraAudience = 'api://00000000-0000-0000-0000-000000000000'
param entraAllowV1Issuer = false
param entraRequiredScopes = ''
param entraRequiredRoles = ''
param existingManagedIdentityId = ''
param containerRegistryName = 'myregistry'
param containerRegistryServer = ''
param externalIngress = true
param targetPort = 8000
param minReplicas = 1
param maxReplicas = 5
param cpu = '0.5'
param memory = '1Gi'
param logRetentionInDays = 30
param logLevel = 'INFO'
param tags = {
  workload: 'entra-mcp-dotnet-starter'
}
