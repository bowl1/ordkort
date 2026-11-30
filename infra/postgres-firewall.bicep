param serverName string
param outboundIpAddresses array

resource postgres 'Microsoft.DBforPostgreSQL/flexibleServers@2024-08-01' existing = {
  name: serverName
}

// 每个可能出口 IP 一条规则，不开放全部 Azure 服务或整个互联网。
resource rules 'Microsoft.DBforPostgreSQL/flexibleServers/firewallRules@2024-08-01' = [for (address, index) in outboundIpAddresses: {
  parent: postgres
  name: 'app-outbound-${index}'
  properties: {
    startIpAddress: address
    endIpAddress: address
  }
}]
