targetScope = 'resourceGroup'

@description('Azure region for all deployed resources.')
param location string = resourceGroup().location

@description('Base name for the Container App and supporting resources (lowercase alphanumeric and hyphens).')
@minLength(3)
@maxLength(24)
param appName string

@description('Fully qualified container image reference to deploy.')
param containerImage string

@description('Microsoft Entra ID tenant ID used to validate bearer tokens.')
param entraTenantId string

@description('Expected JWT audience claim(s) (comma- or whitespace-separated Application ID URI or client ID).')
param entraAudience string

@description('Allow legacy Entra v1.0 access token issuer (https://sts.windows.net/<tenant-id>/).')
param entraAllowV1Issuer bool = false

@description('Optional comma- or whitespace-separated delegated scopes required on incoming tokens.')
param entraRequiredScopes string = ''

@description('Optional comma- or whitespace-separated app roles required on incoming tokens.')
param entraRequiredRoles string = ''

@description('Optional existing User-Assigned Managed Identity resource ID. Leave empty to create a new identity.')
param existingManagedIdentityId string = ''

@description('Optional Azure Container Registry name (without .azurecr.io) to grant AcrPull to the newly created identity.')
param containerRegistryName string = ''

@description('Optional resource group containing the Azure Container Registry. Defaults to the current resource group.')
param containerRegistryResourceGroup string = resourceGroup().name

@description('Optional registry login server (used when reusing an existing identity or an external registry).')
param containerRegistryServer string = ''

@description('Whether the Container App ingress is externally accessible over HTTPS.')
param externalIngress bool = true

@description('Container port that serves /mcp and /healthz.')
@minValue(1)
@maxValue(65535)
param targetPort int = 8000

@description('Minimum number of running replicas.')
@minValue(0)
@maxValue(30)
param minReplicas int = 1

@description('Maximum number of running replicas.')
@minValue(1)
@maxValue(30)
param maxReplicas int = 5

@description('CPU allocation for the container (decimal string, for example 0.5).')
param cpu string = '0.5'

@description('Memory allocation for the container (for example 1Gi).')
param memory string = '1Gi'

@description('Log Analytics retention period in days.')
@minValue(30)
@maxValue(730)
param logRetentionInDays int = 30

@description('Application log level.')
@allowed([
  'DEBUG'
  'INFO'
  'WARNING'
  'ERROR'
])
param logLevel string = 'INFO'

@description('Optional resource tags applied to all resources.')
param tags object = {}

var managedIdentityName = 'id-${appName}'
var workspaceName = 'law-${appName}'
var environmentName = 'cae-${appName}'
var containerAppName = 'ca-${appName}'

var useExistingIdentity = !empty(existingManagedIdentityId)
var assignAcrPull = !empty(containerRegistryName) && !useExistingIdentity

resource managedIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2024-11-30' = if (!useExistingIdentity) {
  name: managedIdentityName
  location: location
  tags: tags
}

module acrPullRole 'modules/acr-pull-role.bicep' = if (assignAcrPull) {
  name: 'acr-pull-${appName}'
  scope: resourceGroup(containerRegistryResourceGroup)
  params: {
    acrName: containerRegistryName
    principalId: managedIdentity!.properties.principalId
  }
}

var effectiveIdentityId = useExistingIdentity ? existingManagedIdentityId : managedIdentity!.id
var effectiveRegistryServer = assignAcrPull ? acrPullRole!.outputs.loginServer : containerRegistryServer

resource logAnalytics 'Microsoft.OperationalInsights/workspaces@2025-07-01' = {
  name: workspaceName
  location: location
  tags: tags
  properties: {
    sku: {
      name: 'PerGB2018'
    }
    retentionInDays: logRetentionInDays
  }
}

resource containerAppsEnv 'Microsoft.App/managedEnvironments@2025-07-01' = {
  name: environmentName
  location: location
  tags: tags
  properties: {
    appLogsConfiguration: {
      destination: 'log-analytics'
      logAnalyticsConfiguration: {
        customerId: logAnalytics.properties.customerId
        sharedKey: logAnalytics.listKeys().primarySharedKey
      }
    }
  }
}

resource containerApp 'Microsoft.App/containerApps@2025-07-01' = {
  name: containerAppName
  location: location
  tags: tags
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: {
      '${effectiveIdentityId}': {}
    }
  }
  properties: {
    managedEnvironmentId: containerAppsEnv.id
    configuration: {
      activeRevisionsMode: 'Single'
      registries: empty(effectiveRegistryServer)
        ? null
        : [
            {
              server: effectiveRegistryServer
              identity: effectiveIdentityId
            }
          ]
      ingress: {
        external: externalIngress
        targetPort: targetPort
        transport: 'http'
        allowInsecure: false
        traffic: [
          {
            latestRevision: true
            weight: 100
          }
        ]
      }
    }
    template: {
      containers: [
        {
          name: 'mcp-dotnet'
          image: containerImage
          resources: {
            cpu: json(cpu)
            memory: memory
          }
          env: [
            {
              name: 'SERVICE_NAME'
              value: appName
            }
            {
              name: 'PORT'
              value: string(targetPort)
            }
            {
              name: 'LOG_LEVEL'
              value: logLevel
            }
            {
              name: 'ENTRA_TENANT_ID'
              value: entraTenantId
            }
            {
              name: 'ENTRA_AUDIENCE'
              value: entraAudience
            }
            {
              name: 'ENTRA_ALLOW_V1_ISSUER'
              value: string(entraAllowV1Issuer)
            }
            {
              name: 'ENTRA_REQUIRED_SCOPES'
              value: entraRequiredScopes
            }
            {
              name: 'ENTRA_REQUIRED_ROLES'
              value: entraRequiredRoles
            }
          ]
          probes: [
            {
              type: 'Startup'
              httpGet: {
                path: '/healthz'
                port: targetPort
                scheme: 'HTTP'
              }
              initialDelaySeconds: 2
              periodSeconds: 5
              timeoutSeconds: 3
              failureThreshold: 12
            }
            {
              type: 'Readiness'
              httpGet: {
                path: '/healthz'
                port: targetPort
                scheme: 'HTTP'
              }
              periodSeconds: 10
              timeoutSeconds: 3
              successThreshold: 1
              failureThreshold: 3
            }
            {
              type: 'Liveness'
              httpGet: {
                path: '/healthz'
                port: targetPort
                scheme: 'HTTP'
              }
              initialDelaySeconds: 10
              periodSeconds: 30
              timeoutSeconds: 5
              failureThreshold: 3
            }
          ]
        }
      ]
      scale: {
        minReplicas: minReplicas
        maxReplicas: maxReplicas
        rules: [
          {
            name: 'http-concurrency'
            http: {
              metadata: {
                concurrentRequests: '20'
              }
            }
          }
        ]
      }
    }
  }
}

@description('Resource ID of the deployed Container App.')
output containerAppId string = containerApp.id

@description('FQDN assigned to the Container App ingress.')
output containerAppFqdn string = containerApp.properties.configuration.ingress.fqdn

@description('Streamable HTTP MCP endpoint URL.')
output mcpEndpointUrl string = 'https://${containerApp.properties.configuration.ingress.fqdn}/mcp'

@description('Health probe endpoint URL.')
output healthzUrl string = 'https://${containerApp.properties.configuration.ingress.fqdn}/healthz'

@description('Resource ID of the Container Apps managed environment.')
output managedEnvironmentId string = containerAppsEnv.id

@description('Resource ID of the Log Analytics workspace.')
output logAnalyticsWorkspaceId string = logAnalytics.id

@description('Resource ID of the user-assigned managed identity attached to the Container App.')
output managedIdentityId string = effectiveIdentityId

@description('Principal ID of the newly created managed identity (empty when reusing an existing identity).')
output managedIdentityPrincipalId string = useExistingIdentity ? '' : managedIdentity!.properties.principalId
