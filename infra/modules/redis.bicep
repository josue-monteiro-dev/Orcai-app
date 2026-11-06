param location string
param tags object
param redisName string

// Azure Managed Redis. The older Azure Cache for Redis tiers no longer accept new caches.
// A cache can be lost without harm, since the API falls back to the database: B0 without high availability is enough.
resource redis 'Microsoft.Cache/redisEnterprise@2025-07-01' = {
  name: redisName
  location: location
  tags: tags
  sku: {
    name: 'Balanced_B0'
  }
  properties: {
    minimumTlsVersion: '1.2'
    highAvailability: 'Disabled'
    publicNetworkAccess: 'Enabled'
  }
}

resource database 'Microsoft.Cache/redisEnterprise/databases@2025-07-01' = {
  parent: redis
  name: 'default'
  properties: {
    clientProtocol: 'Encrypted'
    port: 10000
    clusteringPolicy: 'EnterpriseCluster'
    evictionPolicy: 'AllKeysLRU'
    accessKeysAuthentication: 'Disabled'
    persistence: {
      aofEnabled: false
      rdbEnabled: false
    }
  }
}

output endpoint string = '${redis.properties.hostName}:${database.properties.port}'
