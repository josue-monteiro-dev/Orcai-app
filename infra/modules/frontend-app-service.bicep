param location string
param tags object
param appServiceName string
param appServicePlanId string
param registryLoginServer string
param imageTag string
param googleClientId string
@secure()
param apiProxySecret string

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
      appSettings: [
        {
          name: 'GOOGLE_CLIENT_ID'
          value: googleClientId
        }
        {
          name: 'WEBSITES_PORT'
          value: '8080'
        }
        {
          name: 'API_PROXY_SECRET'
          value: apiProxySecret
        }
        {
          name: 'API_ORIGIN'
          value: 'https://app-orcai-dev-c691-api.azurewebsites.net'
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