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
param googleClientId string
@secure()
param openAiApiKey string
@secure()
param whatsAppAppSecret string
@secure()
param whatsAppWebhookVerifyToken string
@secure()
param whatsAppTokenEncryptionKey string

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
          name: 'WhatsApp__TokenEncryptionKey'
          value: whatsAppTokenEncryptionKey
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