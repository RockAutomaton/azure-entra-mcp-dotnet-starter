targetScope = 'resourceGroup'

@description('Name of the existing Azure Container Registry.')
param acrName string

@description('Principal ID of the managed identity that needs AcrPull access.')
param principalId string

var acrPullRoleDefinitionId = subscriptionResourceId(
  'Microsoft.Authorization/roleDefinitions',
  '7f951dda-4ed3-4680-a7ca-43fe172d538d'
)

resource existingAcr 'Microsoft.ContainerRegistry/registries@2025-11-01' existing = {
  name: acrName
}

resource acrPullRoleAssignment 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(existingAcr.id, principalId, acrPullRoleDefinitionId)
  scope: existingAcr
  properties: {
    roleDefinitionId: acrPullRoleDefinitionId
    principalId: principalId
    principalType: 'ServicePrincipal'
  }
}

@description('Login server of the Azure Container Registry.')
output loginServer string = existingAcr.properties.loginServer

@description('Resource ID of the AcrPull role assignment.')
output roleAssignmentId string = acrPullRoleAssignment.id
