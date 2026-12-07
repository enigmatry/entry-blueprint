// Security audit log: a security-owned Log Analytics workspace with the SecurityAudit_CL table and the data
// collection rule the apps upload to. Deploy it into a resource group owned by the security team, outside the reach
// of the app's CI/CD service principal. See Documentation/security-audit-logging.md.

targetScope = 'resourceGroup'

@description('Prefix of the resource names.')
param namePrefix string = 'enigmatry-entry-blueprint'

param location string = resourceGroup().location

@description('Object ids of the managed identities of the Api and the Scheduler. They get Monitoring Metrics Publisher on the DCR only.')
param appPrincipalIds array

@description('Object id of the Entra group that may read the audit table.')
param readerGroupObjectId string

@minValue(4)
@maxValue(730)
param interactiveRetentionInDays int = 90

@minValue(4)
@maxValue(4383)
param totalRetentionInDays int = 730

var tableName = 'SecurityAudit_CL'
// Must match SecurityAuditOptions.StreamName.
var streamName = 'Custom-SecurityAudit'

var columns = [
  { name: 'TimeGenerated', type: 'datetime' }
  { name: 'EventId', type: 'string' }
  { name: 'EventType', type: 'string' }
  { name: 'Action', type: 'string' }
  { name: 'Outcome', type: 'string' }
  { name: 'ActorId', type: 'string' }
  { name: 'ActorType', type: 'string' }
  { name: 'TargetType', type: 'string' }
  { name: 'TargetId', type: 'string' }
  { name: 'SourceIp', type: 'string' }
  { name: 'UserAgent', type: 'string' }
  { name: 'CorrelationId', type: 'string' }
  { name: 'AppInstance', type: 'string' }
  { name: 'Details', type: 'dynamic' }
]

var roleIds = {
  monitoringMetricsPublisher: '3913510d-42f4-4e42-8a64-420c390055eb'
  logAnalyticsReader: '73c42c96-874c-492b-b04d-ab87d138a893'
}

resource workspace 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: '${namePrefix}-security-audit-law'
  location: location
  properties: {
    sku: { name: 'PerGB2018' }
    retentionInDays: interactiveRetentionInDays
    features: {
      enableLogAccessUsingOnlyResourcePermissions: true
    }
  }
}

resource workspaceLock 'Microsoft.Authorization/locks@2020-05-01' = {
  name: 'security-audit-workspace-cannot-delete'
  scope: workspace
  properties: {
    level: 'CanNotDelete'
    notes: 'Security audit log. Removing it requires the security team.'
  }
}

resource table 'Microsoft.OperationalInsights/workspaces/tables@2022-10-01' = {
  parent: workspace
  name: tableName
  properties: {
    plan: 'Analytics'
    retentionInDays: interactiveRetentionInDays
    totalRetentionInDays: totalRetentionInDays
    schema: {
      name: tableName
      columns: columns
    }
  }
}

resource dataCollectionRule 'Microsoft.Insights/dataCollectionRules@2023-03-11' = {
  name: '${namePrefix}-security-audit-dcr'
  location: location
  kind: 'Direct'
  properties: {
    streamDeclarations: {
      '${streamName}': { columns: columns }
    }
    destinations: {
      logAnalytics: [
        {
          name: 'securityAuditWorkspace'
          workspaceResourceId: workspace.id
        }
      ]
    }
    dataFlows: [
      {
        streams: [ streamName ]
        destinations: [ 'securityAuditWorkspace' ]
        transformKql: 'source'
        outputStream: 'Custom-${tableName}'
      }
    ]
  }
  dependsOn: [ table ]
}

// Append only: no role on the workspace, so the apps can neither query nor purge the table.
resource publisherAssignments 'Microsoft.Authorization/roleAssignments@2022-04-01' = [for principalId in appPrincipalIds: {
  name: guid(dataCollectionRule.id, principalId, roleIds.monitoringMetricsPublisher)
  scope: dataCollectionRule
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roleIds.monitoringMetricsPublisher)
    principalId: principalId
    principalType: 'ServicePrincipal'
  }
}]

resource readerAssignment 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(table.id, readerGroupObjectId, roleIds.logAnalyticsReader)
  scope: table
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roleIds.logAnalyticsReader)
    principalId: readerGroupObjectId
    principalType: 'Group'
  }
}

@description('SecurityAudit:IngestionEndpoint of the apps (Web Deploy parameter "Security Audit Ingestion Endpoint").')
output ingestionEndpoint string = dataCollectionRule.properties.endpoints.logsIngestion

@description('SecurityAudit:DcrImmutableId of the apps (Web Deploy parameter "Security Audit DCR Immutable Id").')
output dcrImmutableId string = dataCollectionRule.properties.immutableId
