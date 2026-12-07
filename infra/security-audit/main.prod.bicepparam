using './main.bicep'

// Fill in the object ids and the retention (check legal and compliance requirements) before deploying.
param appPrincipalIds = [
  '<api-managed-identity-object-id>'
  '<scheduler-managed-identity-object-id>'
]
param readerGroupObjectId = '<security-readers-group-object-id>'
param interactiveRetentionInDays = 90
param totalRetentionInDays = 730
