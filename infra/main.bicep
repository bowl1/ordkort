targetScope = 'resourceGroup'

@description('资源地区；默认与资源组一致。所选地区须支持 .NET 10 和数据库规格。')
param location string = resourceGroup().location

@description('名称前缀：3–12 个小写字母或数字，以字母开头。')
@minLength(3)
@maxLength(12)
param namePrefix string = 'ordkort'

@description('Linux App Service 付费规格，演示项目默认使用 B1。')
@allowed(['B1', 'B2', 'B3'])
param appServiceSku string = 'B1'

@description('PostgreSQL Burstable 规格，部署前检查所在地区的可用性和价格。')
@allowed(['Standard_B1ms', 'Standard_B2s'])
param postgresSku string = 'Standard_B1ms'

@description('数据库管理员密码；使用环境变量或部署提示传入，禁止提交实际密码。')
@secure()
@minLength(12)
@maxLength(128)
param postgresPassword string

// 固定后缀来自资源组 ID，同一资源组重复部署会使用相同资源名称。
var suffix = uniqueString(resourceGroup().id)
var postgresAdmin = 'ordkortadmin'
var databaseName = 'ordkort'

resource plan 'Microsoft.Web/serverfarms@2024-11-01' = {
  name: '${namePrefix}-plan-${suffix}'
  location: location
  kind: 'linux'
  sku: {
    name: appServiceSku
    tier: 'Basic'
    capacity: 1
  }
  properties: {
    reserved: true
  }
}

resource postgres 'Microsoft.DBforPostgreSQL/flexibleServers@2024-08-01' = {
  name: '${namePrefix}-pg-${suffix}'
  location: location
  sku: {
    name: postgresSku
    tier: 'Burstable'
  }
  properties: {
    createMode: 'Default'
    version: '17'
    administratorLogin: postgresAdmin
    administratorLoginPassword: postgresPassword
    storage: {
      storageSizeGB: 32
      autoGrow: 'Disabled'
    }
    backup: {
      backupRetentionDays: 7
      geoRedundantBackup: 'Disabled'
    }
    highAvailability: {
      mode: 'Disabled'
    }
    // 使用公网端点加精确防火墙规则，减少初学项目的网络配置。
    network: {
      publicNetworkAccess: 'Enabled'
    }
    authConfig: {
      passwordAuth: 'Enabled'
      activeDirectoryAuth: 'Disabled'
    }
  }
}

resource database 'Microsoft.DBforPostgreSQL/flexibleServers/databases@2024-08-01' = {
  parent: postgres
  name: databaseName
  properties: {
    charset: 'UTF8'
    collation: 'en_US.utf8'
  }
}

resource app 'Microsoft.Web/sites@2024-11-01' = {
  name: '${namePrefix}-app-${suffix}'
  location: location
  kind: 'app,linux'
  properties: {
    serverFarmId: plan.id
    httpsOnly: true
    siteConfig: {
      linuxFxVersion: 'DOTNETCORE|10.0'
      appCommandLine: 'dotnet Ordkort.Api.dll'
      alwaysOn: true
      ftpsState: 'Disabled'
      minTlsVersion: '1.2'
      scmMinTlsVersion: '1.2'
      healthCheckPath: '/health'
    }
  }
}

// 环境变量名称与 .NET GetConnectionString("Default") 对应。
// 密码用连接字符串的双引号规则转义，支持分号和引号等字符。
resource settings 'Microsoft.Web/sites/config@2024-11-01' = {
  parent: app
  name: 'appsettings'
  properties: {
    ASPNETCORE_ENVIRONMENT: 'Production'
    ConnectionStrings__Default: 'Host=${postgres.properties.fullyQualifiedDomainName};Port=5432;Database=${databaseName};Username=${postgresAdmin};Password="${replace(postgresPassword, '"', '""')}";SSL Mode=VerifyFull'
    SCM_DO_BUILD_DURING_DEPLOYMENT: 'false'
  }
  dependsOn: [database]
}

// 出口地址需等应用创建后才能获取，子部署负责按地址数量生成规则。
module firewall 'postgres-firewall.bicep' = {
  name: '${namePrefix}-database-firewall'
  params: {
    serverName: postgres.name
    outboundIpAddresses: split(app.properties.possibleOutboundIpAddresses, ',')
  }
}

// 只输出公开资源信息，不输出密码或连接字符串。
output appName string = app.name
output appUrl string = 'https://${app.properties.defaultHostName}'
output postgresServerName string = postgres.name
output databaseHost string = postgres.properties.fullyQualifiedDomainName
