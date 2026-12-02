// Bicep 描述目标资源，Azure 根据声明创建或更新它们，不是逐行执行的 Shell。
// 本模板部署到已有资源组，资源组本身由 CLI 单独创建。
targetScope = 'resourceGroup'

// param 是部署时的输入；有默认值的参数可省略，没有默认值的密码必须传入。
// @description 为参数添加说明，@allowed 和长度限制用于校验输入。
@description('资源地区；默认与资源组一致。所选地区须支持 .NET 10 和数据库规格。')
param location string = resourceGroup().location

@description('Static Web Apps 资源地区，与现有后端地区独立；静态页面由全球节点提供。')
// Static Web Apps 不支持 northeurope，且当前订阅的 westeurope 不接受新资源；页面仍由全球边缘节点分发。
param staticWebAppLocation string = 'eastus2'

@description('前端自定义域名（不含 https://），例如 learn-danish.bowen-dev.dk；留空则只使用静态站点默认域名。')
param frontendCustomDomain string = ''

@description('名称前缀：3–12 个小写字母或数字，以字母开头。')
@minLength(3)
@maxLength(12)
param namePrefix string = 'ordkort'

@description('允许 GitHub Actions 部署的 owner/repository，仅信任该仓库 main 分支。')
@minLength(3)
param githubRepository string = 'bowl1/ordkort'

// GitHub 新版 subject 包含永久 ID，必须与运行日志中的 subject 精确一致。
@description('GitHub 仓库所有者永久 ID；更换账号或组织时同步修改。')
@minLength(1)
param githubOwnerId string = '174901566'

@description('GitHub 仓库永久 ID；更换仓库时同步修改。')
@minLength(1)
param githubRepositoryId string = '1478651204'

var githubOidcRepository = '${split(githubRepository, '/')[0]}@${githubOwnerId}/${split(githubRepository, '/')[1]}@${githubRepositoryId}'

@description('Linux App Service 免费规格；当前学习项目仅允许 F1，避免误选付费计划。')
@allowed(['F1'])
param appServiceSku string = 'F1'

@description('PostgreSQL Burstable 规格，部署前检查所在地区的可用性和价格。')
@allowed(['Standard_B1ms', 'Standard_B2s'])
param postgresSku string = 'Standard_B1ms'

@description('数据库管理员密码；使用环境变量或部署提示传入，禁止提交实际密码。')
// 安全参数避免密码作为普通参数显示；不等于自动创建 Key Vault。
// 安全参数也不能硬编码进仓库；连接字符串会写入下方显式声明的 Key Vault。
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
    // F1 使用共享计算资源，不声明付费专用实例的 capacity。
    tier: 'Free'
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

// 只创建免费静态站点，不在部署参数中传 GitHub 账号令牌。
// GitHub Actions 经 OIDC 登录后在运行时读取部署令牌上传 dist，不由 Bicep 自动生成工作流。
resource frontend 'Microsoft.Web/staticSites@2024-11-01' = {
  name: '${namePrefix}-web-${suffix}'
  location: staticWebAppLocation
  sku: {
    name: 'Free'
    tier: 'Free'
  }
  properties: {
    provider: 'Custom'
    stagingEnvironmentPolicy: 'Disabled'
    buildProperties: {
      skipGithubActionWorkflowGeneration: true
    }
  }
}

// 自定义域名需先在 DNS 添加指向默认域名的 CNAME；Free 规格自动签发 HTTPS 证书。
resource frontendDomain 'Microsoft.Web/staticSites/customDomains@2024-11-01' = if (!empty(frontendCustomDomain)) {
  parent: frontend
  name: frontendCustomDomain
  properties: {
    validationMethod: 'cname-delegation'
  }
}

// 对外发布的前端地址；后端 CORS 只放行这一个来源，默认域名打开的页面无法调用 API。
var frontendHostname = empty(frontendCustomDomain) ? frontend.properties.defaultHostname : frontendCustomDomain

// App Service 只发布 .NET API；React 由上方 Static Web App 独立托管。
// Bicep 只准备运行环境，程序发布包仍通过 az webapp deploy 单独上传。
resource app 'Microsoft.Web/sites@2024-11-01' = {
  name: '${namePrefix}-app-${suffix}'
  location: location
  kind: 'app,linux'
  // 系统分配托管身份是网站在 Azure 中的身份，无需在代码里保存登录凭据。
  identity: {
    type: 'SystemAssigned'
  }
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
      // F1 不支持 Always On；空闲后可能卸载，下次访问需要重新启动。
      alwaysOn: false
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

// Key Vault 独立保存秘密；固定前缀加稳定后缀，保持名称在 24 字符限制内。
resource vault 'Microsoft.KeyVault/vaults@2025-05-01' = {
  name: 'ordkortkv-${suffix}'
  location: location
  properties: {
    tenantId: tenant().tenantId
    sku: {
      family: 'A'
      name: 'standard'
    }
    // 使用 Azure RBAC 角色授权，不使用旧式 accessPolicies。
    enableRbacAuthorization: true
    accessPolicies: []
    enableSoftDelete: true
    enablePurgeProtection: true
    softDeleteRetentionInDays: 7
    // 使用公开的 HTTPS 端点，但读取秘密仍必须通过身份和权限检查。
    // Key Vault 引用的请求来源不能简单套用数据库的出口 IP 白名单。
    publicNetworkAccess: 'Enabled'
    networkAcls: {
      defaultAction: 'Allow'
      bypass: 'None'
    }
  }
}

// 整条连接字符串作为一个秘密保存；双引号转义保留密码中的特殊字符。
resource connectionSecret 'Microsoft.KeyVault/vaults/secrets@2025-05-01' = {
  parent: vault
  name: 'database-connection'
  properties: {
    value: 'Host=${postgres.properties.fullyQualifiedDomainName};Port=5432;Database=${databaseName};Username=${postgresAdmin};Password="${replace(postgresPassword, '"', '""')}";SSL Mode=VerifyFull'
  }
}

// Secrets User 是内置只读角色；网站不能用它写秘密或管理保管库。
var secretsUserRoleId = subscriptionResourceId('Microsoft.Authorization/roleDefinitions', '4633458b-17de-408a-b874-0445c86b69e6')
resource secretReader 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: vault
  // GUID 根据保管库、网站资源和角色生成，重复部署使用同一个授权资源。
  name: guid(vault.id, app.id, secretsUserRoleId)
  properties: {
    principalId: app.identity.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: secretsUserRoleId
  }
}

// App Service 保存引用，由平台用网站身份读取秘密并注入进程环境。
// C# 仍使用 GetConnectionString("Default")，不需要新增 Key Vault SDK。
resource settings 'Microsoft.Web/sites/config@2024-11-01' = {
  parent: app
  name: 'appsettings'
  properties: {
    // Production 关闭开发 CORS 和文档，只允许配置的静态站点来源。
    ASPNETCORE_ENVIRONMENT: 'Production'
    // 两个服务域名不同，后端精确允许前端 HTTPS 来源；这不是用户身份认证。
    Cors__FrontendOrigin: 'https://${frontendHostname}'
    // 双下划线对应 ConnectionStrings:Default；这里不再保存实际密码。
    // 不固定秘密版本，允许平台后续刷新到最新版本；这不是自动轮换数据库密码。
    ConnectionStrings__Default: '@Microsoft.KeyVault(SecretUri=${vault.properties.vaultUri}secrets/${connectionSecret.name})'
    // 本地已经构建好前后端，Azure 接收 ZIP 后不再重新构建源码。
    SCM_DO_BUILD_DURING_DEPLOYMENT: 'false'
  }
  // 等数据库和读取授权创建后再设置引用；秘密依赖由上面的资源引用自动推导。
  // RBAC 传播仍可能延迟，真实部署后需要验证引用解析成功。
  dependsOn: [database, secretReader]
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
output keyVaultName string = vault.name
output frontendName string = frontend.name
output frontendUrl string = 'https://${frontendHostname}'


// 部署身份与网站读取 Key Vault 的运行身份分开，不需要客户端密码。
resource githubDeployer 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: '${namePrefix}-github-${suffix}'
  location: location
}

// GitHub 为 main 分支签发短期 OIDC token，Entra 校验仓库、分支与 audience。
resource githubTrust 'Microsoft.ManagedIdentity/userAssignedIdentities/federatedIdentityCredentials@2023-01-31' = {
  parent: githubDeployer
  name: 'github-main'
  properties: {
    issuer: 'https://token.actions.githubusercontent.com'
    subject: 'repo:${githubOidcRepository}:ref:refs/heads/main'
    audiences: ['api://AzureADTokenExchange']
  }
}

// Website Contributor 只作用于这个 API 应用，不授予订阅级权限。
resource githubApiRole 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: app
  name: guid(app.id, githubDeployer.id, 'api-deployment')
  properties: {
    principalId: githubDeployer.properties.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', 'de139f84-1756-47ae-9be6-808fbbe84772')
  }
}

// Contributor 严格限定到这个静态站点，用于读取发布令牌并部署；不是资源组/订阅 Contributor。
resource githubFrontendRole 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: frontend
  name: guid(frontend.id, githubDeployer.id, 'frontend-deployment')
  properties: {
    principalId: githubDeployer.properties.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', 'b24988ac-6180-42a0-ab88-20f7382dd24c')
  }
}

// 这些 ID 是公开标识，不是密码；配置为 GitHub Variables 即可。
output deploymentClientId string = githubDeployer.properties.clientId
output deploymentTenantId string = tenant().tenantId
output deploymentSubscriptionId string = subscription().subscriptionId

// PR 预览身份独立于 main 发布身份；不获得应用写入和数据面权限。
resource githubPreview 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: '${namePrefix}-preview-${suffix}'
  location: location
}

resource githubPreviewTrust 'Microsoft.ManagedIdentity/userAssignedIdentities/federatedIdentityCredentials@2023-01-31' = {
  parent: githubPreview
  name: 'github-pr'
  properties: {
    issuer: 'https://token.actions.githubusercontent.com'
    subject: 'repo:${githubOidcRepository}:pull_request'
    audiences: ['api://AzureADTokenExchange']
  }
}

// Reader 本身没有 whatIf/action；只额外允许预览和验证，不允许实际部署。
resource previewRole 'Microsoft.Authorization/roleDefinitions@2022-04-01' = {
  name: guid(resourceGroup().id, 'ordkort-infrastructure-preview')
  properties: {
    roleName: 'Ordkort infrastructure preview ${suffix}'
    description: 'Read resources and preview Bicep changes without deploying.'
    type: 'CustomRole'
    assignableScopes: [resourceGroup().id]
    permissions: [{
      actions: [
        '*/read'
        'Microsoft.Resources/deployments/whatIf/action'
        'Microsoft.Resources/deployments/validate/action'
      ]
      notActions: []
      dataActions: []
      notDataActions: []
    }]
  }
}

resource githubPreviewRole 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(resourceGroup().id, githubPreview.id, 'infrastructure-preview')
  properties: {
    principalId: githubPreview.properties.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: previewRole.id
  }
}

output previewClientId string = githubPreview.properties.clientId
