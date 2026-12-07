using './main.bicep'

// Fill in the object ids, retention (check legal and compliance requirements) and recipients before deploying.
param appPrincipalIds = [
  '<api-managed-identity-object-id>'
  '<scheduler-managed-identity-object-id>'
]
param readerGroupObjectId = '<security-readers-group-object-id>'
param interactiveRetentionInDays = 90
param totalRetentionInDays = 730
param wormRetentionInDays = 730
param lockImmutabilityPolicy = true
param alertEmailAddresses = [
  '<security-team-mailbox>'
]
param appInsightsResourceId = '<application-insights-resource-id>'
