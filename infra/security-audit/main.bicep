// Security audit log: a security-owned Log Analytics workspace with the SecurityAudit_CL table, the data collection
// rule the apps upload to, a WORM export and the alert rules. Deploy it into a resource group owned by the security
// team, outside the reach of the app's CI/CD service principal. See Documentation/security-audit-logging.md.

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

@minValue(1)
param wormRetentionInDays int = 730

@description('Locks the WORM policy. Irreversible: the storage account cannot be deleted before every blob has expired. Keep false outside production.')
param lockImmutabilityPolicy bool = false

param alertEmailAddresses array = []

@description('Optional Application Insights resource id of the apps, for the audit.failed and audit.dropped alert.')
param appInsightsResourceId string = ''

var tableName = 'SecurityAudit_CL'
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

// Account-level (version-level) WORM, so it also covers the am-* container that the data export creates itself.
resource exportStorage 'Microsoft.Storage/storageAccounts@2023-05-01' = {
  name: take(toLower(replace('${namePrefix}audit${uniqueString(resourceGroup().id)}', '-', '')), 24)
  location: location
  kind: 'StorageV2'
  sku: { name: 'Standard_GRS' }
  properties: {
    minimumTlsVersion: 'TLS1_2'
    allowBlobPublicAccess: false
    allowSharedKeyAccess: false
    supportsHttpsTrafficOnly: true
    immutableStorageWithVersioning: {
      enabled: true
      immutabilityPolicy: {
        immutabilityPeriodSinceCreationInDays: wormRetentionInDays
        state: lockImmutabilityPolicy ? 'Locked' : 'Unlocked'
        // Data export appends to hourly blobs.
        allowProtectedAppendWrites: true
      }
    }
  }
}

resource exportBlobService 'Microsoft.Storage/storageAccounts/blobServices@2023-05-01' = {
  parent: exportStorage
  name: 'default'
  properties: {
    isVersioningEnabled: true
  }
}

resource exportStorageLock 'Microsoft.Authorization/locks@2020-05-01' = {
  name: 'security-audit-export-cannot-delete'
  scope: exportStorage
  properties: {
    level: 'CanNotDelete'
    notes: 'WORM copy of the security audit log.'
  }
}

resource dataExport 'Microsoft.OperationalInsights/workspaces/dataExports@2020-08-01' = {
  parent: workspace
  name: 'security-audit-worm'
  properties: {
    destination: { resourceId: exportStorage.id }
    tableNames: [ tableName ]
    enable: true
  }
  dependsOn: [ table, exportBlobService ]
}

resource actionGroup 'Microsoft.Insights/actionGroups@2023-01-01' = {
  name: '${namePrefix}-security-audit-ag'
  location: 'global'
  properties: {
    groupShortName: 'secaudit'
    enabled: true
    emailReceivers: [for (address, index) in alertEmailAddresses: {
      name: 'security-${index}'
      emailAddress: address
      useCommonAlertSchema: true
    }]
  }
}

// Starting points; tune the thresholds after a baseline period.
var workspaceAlerts = [
  {
    name: 'failed-login-burst-per-ip'
    description: 'More than 10 failed logins from one source IP in 5 minutes.'
    severity: 2
    window: 'PT5M'
    operator: 'GreaterThan'
    threshold: 0
    query: '${tableName} | where Action == "Login" and Outcome == "Failure" | summarize Failures = count() by SourceIp, bin(TimeGenerated, 5m) | where Failures > 10'
  }
  {
    name: 'failed-login-burst-per-account'
    description: 'More than 5 failed logins for one account in 5 minutes.'
    severity: 2
    window: 'PT5M'
    operator: 'GreaterThan'
    threshold: 0
    query: '${tableName} | where Action == "Login" and Outcome == "Failure" | summarize Failures = count(), Ips = dcount(SourceIp) by ActorId, bin(TimeGenerated, 5m) | where Failures > 5'
  }
  {
    name: 'access-denied-spike-per-principal'
    description: 'More than 20 denied requests for one principal in 5 minutes.'
    severity: 3
    window: 'PT5M'
    operator: 'GreaterThan'
    threshold: 0
    query: '${tableName} | where EventType == "Authorization" and Outcome == "Failure" | summarize Denied = count() by ActorId, bin(TimeGenerated, 5m) | where Denied > 20'
  }
  {
    name: 'audit-silence'
    description: 'No heartbeat in the audit table for 15 minutes: the apps stopped reporting.'
    severity: 1
    window: 'PT15M'
    operator: 'LessThan'
    threshold: 1
    query: '${tableName} | where EventType == "Heartbeat"'
  }
]

resource workspaceAlertRules 'Microsoft.Insights/scheduledQueryRules@2023-12-01' = [for alert in workspaceAlerts: {
  name: '${namePrefix}-security-audit-${alert.name}'
  location: location
  properties: {
    description: alert.description
    severity: alert.severity
    enabled: true
    scopes: [ workspace.id ]
    evaluationFrequency: 'PT5M'
    windowSize: alert.window
    criteria: {
      allOf: [
        {
          query: alert.query
          timeAggregation: 'Count'
          operator: alert.operator
          threshold: alert.threshold
          failingPeriods: {
            numberOfEvaluationPeriods: 1
            minFailingPeriodsToAlert: 1
          }
        }
      ]
    }
    actions: {
      actionGroups: [ actionGroup.id ]
    }
  }
  dependsOn: [ table ]
}]

resource pipelineAlertRule 'Microsoft.Insights/scheduledQueryRules@2023-12-01' = if (!empty(appInsightsResourceId)) {
  name: '${namePrefix}-security-audit-pipeline-failures'
  location: location
  properties: {
    description: 'The apps report failed uploads or dropped audit events (audit.failed / audit.dropped).'
    severity: 2
    enabled: true
    scopes: [ appInsightsResourceId ]
    evaluationFrequency: 'PT5M'
    windowSize: 'PT5M'
    criteria: {
      allOf: [
        {
          query: 'customMetrics | where name in ("audit.failed", "audit.dropped") | summarize Total = sum(valueSum)'
          timeAggregation: 'Total'
          metricMeasureColumn: 'Total'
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
      actionGroups: [ actionGroup.id ]
    }
  }
}

@description('SecurityAudit:IngestionEndpoint of the apps (Web Deploy parameter "Security Audit Ingestion Endpoint").')
output ingestionEndpoint string = dataCollectionRule.properties.endpoints.logsIngestion

@description('SecurityAudit:DcrImmutableId of the apps (Web Deploy parameter "Security Audit DCR Immutable Id").')
output dcrImmutableId string = dataCollectionRule.properties.immutableId
