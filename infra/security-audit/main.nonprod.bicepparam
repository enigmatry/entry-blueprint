using './main.bicep'

// Fill in the object ids for the environment before deploying.
param appPrincipalIds = [
  '<api-managed-identity-object-id>'
  '<scheduler-managed-identity-object-id>'
]
param readerGroupObjectId = '<security-readers-group-object-id>'
param interactiveRetentionInDays = 30
param totalRetentionInDays = 90
param wormRetentionInDays = 30
param lockImmutabilityPolicy = false
param alertEmailAddresses = []
