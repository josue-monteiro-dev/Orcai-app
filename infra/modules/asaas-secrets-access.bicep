// Deployed into the resource group of the shared ClinicOS Key Vault.
// The Orçaí API reads only the Asaas secrets it needs, not the whole vault.
param keyVaultName string
param secretNames array
param apiPrincipalId string

resource keyVault 'Microsoft.KeyVault/vaults@2023-07-01' existing = {
  name: keyVaultName
}

var secretsUserRoleDefinitionId = '4633458b-17de-408a-b874-0445c86b69e6'

resource secrets 'Microsoft.KeyVault/vaults/secrets@2023-07-01' existing = [for name in secretNames: {
  parent: keyVault
  name: name
}]

resource secretReaders 'Microsoft.Authorization/roleAssignments@2022-04-01' = [for (name, i) in secretNames: {
  name: guid(keyVault.id, name, apiPrincipalId, secretsUserRoleDefinitionId)
  scope: secrets[i]
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', secretsUserRoleDefinitionId)
    principalId: apiPrincipalId
    principalType: 'ServicePrincipal'
  }
}]
