param location string
param tags object
param appServiceName string
param appServicePlanId string
param registryLoginServer string
param imageTag string
param frontendOrigin string
param postgresHost string
param databaseName string
param postgresUser string
@secure()
param jwtKey string
@secure()
param apiProxySecret string
param redisEndpoint string
param applicationInsightsConnectionString string
param googleClientId string
@secure()
param openAiApiKey string
@secure()
param whatsAppAppSecret string
@secure()
param whatsAppWebhookVerifyToken string
@secure()
param tokenEncryptionKey string
param asaasEnabled bool
param asaasEnvironment string
param asaasKeyVaultName string
param asaasApiKeySecretName string
param asaasWebhookTokenSecretName string
param emailEndpoint string
param emailFrom string
param emailReplyTo string

resource appService 'Microsoft.Web/sites@2024-04-01' = {
  name: appServiceName
  location: location
  kind: 'app,linux,container'
  tags: tags
  identity: {
    type: 'SystemAssigned'
  }
  properties: {
    serverFarmId: appServicePlanId
    httpsOnly: true
    siteConfig: {
      alwaysOn: true
      ftpsState: 'Disabled'
      minTlsVersion: '1.2'
      linuxFxVersion: 'DOCKER|${registryLoginServer}/${imageTag}'
      acrUseManagedIdentityCreds: true
      healthCheckPath: '/health/live'
      cors: {
        allowedOrigins: [
          frontendOrigin
        ]
        supportCredentials: false
      }
      appSettings: [
        {
          name: 'ASPNETCORE_ENVIRONMENT'
          value: 'Production'
        }
        {
          name: 'ASPNETCORE_HTTP_PORTS'
          value: '8080'
        }
        {
          name: 'WEBSITES_PORT'
          value: '8080'
        }
        {
          name: 'ConnectionStrings__Database'
          value: 'Host=${postgresHost};Database=${databaseName};Username=${postgresUser};SSL Mode=Require'
        }
        {
          name: 'ConnectionStrings:Database'
          value: 'Host=${postgresHost};Database=${databaseName};Username=${postgresUser};SSL Mode=Require'
        }
        {
          name: 'Frontend__Origin'
          value: frontendOrigin
        }
        {
          name: 'Jwt__Key'
          value: jwtKey
        }
        {
          name: 'Proxy__SharedSecret'
          value: apiProxySecret
        }
        {
          name: 'Redis__Endpoint'
          value: redisEndpoint
        }
        {
          // Migrations run in scripts/deploy.ps1 with an admin login: the API's database user does not own the tables.
          name: 'Database__MigrateOnStartup'
          value: 'false'
        }
        {
          name: 'APPLICATIONINSIGHTS_CONNECTION_STRING'
          value: applicationInsightsConnectionString
        }
        {
          name: 'Google__ClientId'
          value: googleClientId
        }
        {
          name: 'OpenAI__ApiKey'
          value: openAiApiKey
        }
        {
          name: 'WhatsApp__AppSecret'
          value: whatsAppAppSecret
        }
        {
          name: 'WhatsApp__WebhookVerifyToken'
          value: whatsAppWebhookVerifyToken
        }
        {
          name: 'Security__TokenEncryptionKey'
          value: tokenEncryptionKey
        }
        {
          name: 'Asaas__Enabled'
          value: asaasEnabled ? 'true' : 'false'
        }
        {
          name: 'Asaas__Environment'
          value: asaasEnvironment
        }
        {
          name: 'Asaas__ApiKey'
          value: '@Microsoft.KeyVault(VaultName=${asaasKeyVaultName};SecretName=${asaasApiKeySecretName})'
        }
        {
          name: 'Asaas__WebhookToken'
          value: '@Microsoft.KeyVault(VaultName=${asaasKeyVaultName};SecretName=${asaasWebhookTokenSecretName})'
        }
        {
          name: 'Email__AcsEndpoint'
          value: emailEndpoint
        }
        {
          name: 'Email__From'
          value: emailFrom
        }
        {
          name: 'Email__ReplyTo'
          value: emailReplyTo
        }
        {
          name: 'PGHOST'
          value: postgresHost
        }
        {
          name: 'PGDATABASE'
          value: databaseName
        }
        {
          name: 'PGUSER'
          value: postgresUser
        }
        {
          name: 'PGSSLMODE'
          value: 'require'
        }
        {
          name: 'Postgres__UseManagedIdentity'
          value: 'true'
        }
      ]
    }
  }
}

resource scmAuth 'Microsoft.Web/sites/basicPublishingCredentialsPolicies@2024-04-01' = {
  parent: appService
  name: 'scm'
  properties: {
    allow: true
  }
}

resource ftpAuth 'Microsoft.Web/sites/basicPublishingCredentialsPolicies@2024-04-01' = {
  parent: appService
  name: 'ftp'
  properties: {
    allow: false
  }
}

output principalId string = appService.identity.principalId
output url string = 'https://${appService.properties.defaultHostName}'