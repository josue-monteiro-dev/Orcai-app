// E-mail of the platform (password reset, trial reminders, admin notices) through Azure Communication Services.
// The API sends with its managed identity (role in role-assignments.bicep), so no key or password is stored.
// The Azure managed domain sends from DoNotReply@<random>.azurecomm.net; a custom domain can be linked later.
param emailServiceName string
param communicationServiceName string
param tags object
@description('Where the e-mail data is stored at rest.')
param dataLocation string = 'Brazil'

resource emailService 'Microsoft.Communication/emailServices@2023-04-01' = {
  name: emailServiceName
  location: 'global'
  tags: tags
  properties: {
    dataLocation: dataLocation
  }
}

resource managedDomain 'Microsoft.Communication/emailServices/domains@2023-04-01' = {
  parent: emailService
  name: 'AzureManagedDomain'
  location: 'global'
  tags: tags
  properties: {
    domainManagement: 'AzureManaged'
    userEngagementTracking: 'Disabled'
  }
}

resource communicationService 'Microsoft.Communication/communicationServices@2023-04-01' = {
  name: communicationServiceName
  location: 'global'
  tags: tags
  properties: {
    dataLocation: dataLocation
    linkedDomains: [
      managedDomain.id
    ]
  }
}

output endpoint string = 'https://${communicationService.properties.hostName}'
output senderAddress string = 'DoNotReply@${managedDomain.properties.mailFromSenderDomain}'
