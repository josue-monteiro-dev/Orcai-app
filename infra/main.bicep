targetScope = 'subscription'

@minLength(1)
@maxLength(64)
param environmentName string

@minLength(1)
param location string

param sessionId string
param deployedBy string
param createdAt string
param entraAdminObjectId string
param entraAdminName string
@allowed(['User', 'Group', 'ServicePrincipal'])
param entraAdminType string = 'User'
param apiImageTag string
param frontendImageTag string
@secure()
param jwtKey string
@description('Proves to the API that a request came through the front proxy. Any long random value.')
@secure()
param apiProxySecret string
param googleClientId string = ''
@secure()
param openAiApiKey string = ''
@secure()
param whatsAppAppSecret string = ''
@secure()
param whatsAppWebhookVerifyToken string = ''
@secure()
param tokenEncryptionKey string = ''
@description('Asaas checkout of the Orçaí account. The secrets live in the Orçaí Key Vault and the API reads them with its managed identity.')
param asaasEnabled bool = true
@allowed(['Sandbox', 'Live'])
param asaasEnvironment string = 'Live'
param keyVaultName string = 'kv-orcai-dev-c691'
param asaasApiKeySecretName string = 'asaas-api-key'
@description('Access token of the Orçaí webhook in the Asaas panel.')
param asaasWebhookTokenSecretName string = 'asaas-webhook-token'
@description('Where replies to the platform e-mails go: the Azure managed sender does not receive mail.')
param emailReplyTo string = 'useapporcai@outlook.com'
var tags = {
  'app-onboard-skill': 'true'
  'app-onboard-session-id': sessionId
  'created-at': createdAt
  environment: environmentName
  'deployed-by': deployedBy
}

resource rg 'Microsoft.Resources/resourceGroups@2023-07-01' = {
  name: 'rg-orcai-dev-c691'
  location: location
  tags: tags
}

module plan './modules/app-service-plan.bicep' = {
  name: 'app-service-plan'
  scope: rg
  params: {
    location: location
    tags: tags
    planName: 'asp-orcai-dev-c691'
  }
}

module registry './modules/container-registry.bicep' = {
  name: 'container-registry'
  scope: rg
  params: {
    location: location
    tags: tags
    registryName: 'crorcaidevc691'
  }
}

module monitoring './modules/monitoring.bicep' = {
  name: 'monitoring'
  scope: rg
  params: {
    location: location
    tags: tags
    workspaceName: 'log-orcai-dev-c691'
    applicationInsightsName: 'appi-orcai-dev-c691'
  }
}

module database './modules/postgresql.bicep' = {
  name: 'postgresql'
  scope: rg
  params: {
    location: location
    tags: tags
    serverName: 'pg-orcai-dev-c691'
    databaseName: 'orcai'
    entraAdminObjectId: entraAdminObjectId
    entraAdminName: entraAdminName
    entraAdminType: entraAdminType
  }
}

module communication './modules/communication.bicep' = {
  name: 'communication'
  scope: rg
  params: {
    tags: tags
    emailServiceName: 'acs-email-orcai-dev-c691'
    communicationServiceName: 'acs-orcai-dev-c691'
  }
}

module redis './modules/redis.bicep' = {
  name: 'redis'
  scope: rg
  params: {
    location: location
    tags: tags
    redisName: 'redis-orcai-dev-c691'
  }
}

module frontend './modules/frontend-app-service.bicep' = {
  name: 'frontend-app-service'
  scope: rg
  params: {
    location: location
    tags: tags
    appServiceName: 'app-orcai-dev-c691-web'
    appServicePlanId: plan.outputs.id
    registryLoginServer: registry.outputs.loginServer
    imageTag: frontendImageTag
    googleClientId: googleClientId
    apiProxySecret: apiProxySecret
  }
}

module api './modules/api-app-service.bicep' = {
  name: 'api-app-service'
  scope: rg
  params: {
    location: location
    tags: tags
    appServiceName: 'app-orcai-dev-c691-api'
    appServicePlanId: plan.outputs.id
    registryLoginServer: registry.outputs.loginServer
    imageTag: apiImageTag
    frontendOrigin: frontend.outputs.url
    postgresHost: database.outputs.fullyQualifiedDomainName
    databaseName: 'orcai'
    postgresUser: 'app-orcai-dev-c691-api'
    jwtKey: jwtKey
    apiProxySecret: apiProxySecret
    redisEndpoint: redis.outputs.endpoint
    applicationInsightsConnectionString: monitoring.outputs.connectionString
    googleClientId: googleClientId
    openAiApiKey: openAiApiKey
    whatsAppAppSecret: whatsAppAppSecret
    whatsAppWebhookVerifyToken: whatsAppWebhookVerifyToken
    tokenEncryptionKey: tokenEncryptionKey
    asaasEnabled: asaasEnabled
    asaasEnvironment: asaasEnvironment
    asaasKeyVaultName: keyVaultName
    asaasApiKeySecretName: asaasApiKeySecretName
    asaasWebhookTokenSecretName: asaasWebhookTokenSecretName
    emailEndpoint: communication.outputs.endpoint
    emailFrom: communication.outputs.senderAddress
    emailReplyTo: emailReplyTo
  }
}

module roleAssignments './modules/role-assignments.bicep' = {
  name: 'role-assignments'
  scope: rg
  params: {
    registryName: 'crorcaidevc691'
    apiPrincipalId: api.outputs.principalId
    frontendPrincipalId: frontend.outputs.principalId
    redisName: 'redis-orcai-dev-c691'
    communicationServiceName: 'acs-orcai-dev-c691'
  }
}

module keyVault './modules/key-vault.bicep' = {
  name: 'key-vault'
  scope: rg
  params: {
    name: keyVaultName
    location: location
    tags: tags
    apiPrincipalId: api.outputs.principalId
    adminObjectId: entraAdminObjectId
    adminPrincipalType: entraAdminType
  }
}

output resourceGroupName string = rg.name
output frontendUrl string = frontend.outputs.url
output apiUrl string = api.outputs.url
output acrLoginServer string = registry.outputs.loginServer
output postgresFqdn string = database.outputs.fullyQualifiedDomainName
output redisEndpoint string = redis.outputs.endpoint
