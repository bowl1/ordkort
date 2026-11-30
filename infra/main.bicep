// Bicep 描述目标资源，Azure 根据声明创建或更新它们，不是逐行执行的 Shell。
// 本模板部署到已有资源组，资源组本身由 CLI 单独创建。
targetScope = 'resourceGroup'

// param 是部署时的输入；有默认值的参数可省略，没有默认值的密码必须传入。
// @description 为参数添加说明，@allowed 和长度限制用于校验输入。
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
// 安全参数避免密码作为普通参数显示；不等于自动创建 Key Vault。
// 安全参数也不能硬编码进仓库，应用最终仍需从 App Service 设置中读取它。
@secure()
@minLength(12)
@maxLength(128)
param postgresPassword string

// 固定后缀来自资源组 ID，同一资源组重复部署会使用相同资源名称。
// var 是根据输入计算的局部值；uniqueString 是稳定后缀，不是每次生成的随机值。
var suffix = uniqueString(resourceGroup().id)
var postgresAdmin = 'ordkortadmin'
var databaseName = 'ordkort'

// resource 后的 plan 是模板内部引用名；name 才是 Azure 中实际显示的资源名称。
// 类型字符串中的 @2024-11-01 是 Azure 管理 API 版本，不是 .NET 或 Linux 版本。
// App Service Plan 决定网站使用的计算资源和计费规格，网站本身在下方单独定义。
resource plan 'Microsoft.Web/serverfarms@2024-11-01' = {
  // ${...} 把变量值插入字符串，类似 C# 的字符串插值。
  name: '${namePrefix}-plan-${suffix}'
  location: location
  kind: 'linux'
  sku: {
    name: appServiceSku
    tier: 'Basic'
    // 单实例适合当前演示；不是数据库数量，也不是 CPU 核数。
    capacity: 1
  }
  properties: {
    // Azure 对 Linux App Service Plan 要求此属性，不表示预留实例购买。
    reserved: true
  }
}

// 这是托管的 PostgreSQL 服务器，由 Azure 维护；不是运行本地 Compose 的数据库容器。
// 服务器与里面的 ordkort 数据库是两个 Azure 资源。
resource postgres 'Microsoft.DBforPostgreSQL/flexibleServers@2024-08-01' = {
  name: '${namePrefix}-pg-${suffix}'
  location: location
  sku: {
    name: postgresSku
    // Burstable 适合负载较轻、偶尔突发的项目；规格名由 postgresSku 指定。
    tier: 'Burstable'
  }
  properties: {
    // Default 表示普通创建模式，不是从备份恢复；重复部署仍更新同名资源。
    createMode: 'Default'
    version: '17'
    // 当前项目直接使用管理员连接；密码来自安全输入，不是仓库中的固定值。
    administratorLogin: postgresAdmin
    administratorLoginPassword: postgresPassword
    storage: {
      // 分配 32 GiB 存储并关闭自动扩容，后续需要时再明确调整。
      storageSizeGB: 32
      autoGrow: 'Disabled'
    }
    backup: {
      // 保留 7 天备份；禁用跨地区备份不等于关闭普通备份。
      backupRetentionDays: 7
      geoRedundantBackup: 'Disabled'
    }
    highAvailability: {
      // 当前不配置高可用备用节点，减少学习项目的资源开销。
      mode: 'Disabled'
    }
    // 使用公网端点加精确防火墙规则，减少初学项目的网络配置。
    network: {
      // 公网端点仍受防火墙和数据库账号限制，Enabled 不代表所有人都能连接。
      publicNetworkAccess: 'Enabled'
    }
    // 使用 PostgreSQL 用户名/密码认证，暂不配置 Microsoft Entra 身份认证。
    authConfig: {
      passwordAuth: 'Enabled'
      activeDirectoryAuth: 'Disabled'
    }
  }
}

// parent 表示数据库属于上面的服务器，Azure 会推导创建顺序。
// 这里只创建空数据库；业务表由应用启动时的 EF Core 迁移创建。
resource database 'Microsoft.DBforPostgreSQL/flexibleServers/databases@2024-08-01' = {
  parent: postgres
  name: databaseName
  properties: {
    // UTF-8 保存丹麦语和中文；collation 指定数据库的排序规则。
    charset: 'UTF8'
    collation: 'en_US.utf8'
  }
}

// 创建实际运行应用的网站：同一个 .NET 进程提供 API 和 React 静态文件。
// Bicep 只准备运行环境，程序发布包仍通过 az webapp deploy 单独上传。
resource app 'Microsoft.Web/sites@2024-11-01' = {
  name: '${namePrefix}-app-${suffix}'
  location: location
  kind: 'app,linux'
  properties: {
    // .id 是资源完整标识；引用 plan.id 也让 Azure 自动等待 Plan 创建完成。
    serverFarmId: plan.id
    // 强制浏览器使用 HTTPS；这是网站入口配置，不是数据库 TLS 配置。
    httpsOnly: true
    siteConfig: {
      // 选择 Azure 内置 .NET 10 运行时，不需要上传自定义 Docker 镜像。
      linuxFxVersion: 'DOTNETCORE|10.0'
      // ZIP 解压到网站目录后，执行发布包中的后端入口 DLL。
      appCommandLine: 'dotnet Ordkort.Api.dll'
      // 避免应用因空闲而卸载；这不保证程序永远不会重启或发生故障。
      alwaysOn: true
      // 使用 CLI 上传 ZIP，所以关闭不需要的 FTP/FTPS 发布入口。
      ftpsState: 'Disabled'
      // 网站与部署管理端点都至少使用 TLS 1.2。SCM 是部署管理端点。
      minTlsVersion: '1.2'
      scmMinTlsVersion: '1.2'
      // Azure 检查应用是否能响应；现有 /health 不持续探测数据库连接。
      healthCheckPath: '/health'
    }
  }
}

// 环境变量名称与 .NET GetConnectionString("Default") 对应。
// 密码用连接字符串的双引号规则转义，支持分号和引号等字符。
// appsettings 是 App Service 的环境配置，不是修改仓库中的 appsettings.json。
resource settings 'Microsoft.Web/sites/config@2024-11-01' = {
  parent: app
  name: 'appsettings'
  properties: {
    // Production 关闭本项目的开发 CORS、Scalar 和 OpenAPI 文档入口。
    ASPNETCORE_ENVIRONMENT: 'Production'
    // 双下划线映射为 .NET 配置的冒号，即 ConnectionStrings:Default。
    // 使用云端数据库域名；VerifyFull 同时验证 TLS 证书和主机名。
    ConnectionStrings__Default: 'Host=${postgres.properties.fullyQualifiedDomainName};Port=5432;Database=${databaseName};Username=${postgresAdmin};Password="${replace(postgresPassword, '"', '""')}";SSL Mode=VerifyFull'
    // 本地已经构建好前后端，Azure 接收 ZIP 后不再重新构建源码。
    SCM_DO_BUILD_DURING_DEPLOYMENT: 'false'
  }
  // 显式等待空数据库创建后再配置连接；只控制资源配置顺序，不代表应用已上线。
  dependsOn: [database]
}

// 出口地址需等应用创建后才能获取，子部署负责按地址数量生成规则。
// module 引用另一份模板；params 是传给子模板的参数。
// 引用资源属性会推导依赖，不必根据文件中代码出现的位置安排先后顺序。
module firewall 'postgres-firewall.bicep' = {
  name: '${namePrefix}-database-firewall'
  params: {
    serverName: postgres.name
    // Azure 返回逗号分隔的地址字符串，split 转成数组供子模板循环使用。
    // 使用全部可能出口地址，因为应用连接数据库时可能从其中任一地址发起。
    outboundIpAddresses: split(app.properties.possibleOutboundIpAddresses, ',')
  }
}

// 只输出公开资源信息，不输出密码或连接字符串。
// output 是部署结束可查询的结果；后续 CLI 可读取 appName 上传发布包。
output appName string = app.name
output appUrl string = 'https://${app.properties.defaultHostName}'
output postgresServerName string = postgres.name
output databaseHost string = postgres.properties.fullyQualifiedDomainName
