// Bicep 描述目标资源，Azure 根据声明创建或更新它们，不是逐行执行的 Shell。
// 本模板部署到已有资源组，资源组本身由 CLI 单独创建。
targetScope = 'resourceGroup'

// param 是部署时的输入；Entra 管理员标识是公开配置，不是数据库密码。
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

@description('Entra 管理员用户的 Object ID，不是 Client ID。')
@minLength(36)
@maxLength(36)
param postgresEntraAdminObjectId string

@description('Entra 管理员用户名，例如 Azure 账号的 userPrincipalName。')
@minLength(1)
param postgresEntraAdminName string

@description('迁移阶段：准备、网站托管身份连接、最后禁用密码。新建环境直接使用 entraOnly。')
@allowed(['prepare', 'managedIdentity', 'entraOnly'])
param databaseAuthStage string = 'entraOnly'

// 固定后缀来自资源组 ID，同一资源组重复部署会使用相同资源名称。
// var 是根据输入计算的局部值；uniqueString 是稳定后缀，不是每次生成的随机值。
var suffix = uniqueString(resourceGroup().id)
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
    // 更新已有服务器时不重设本地管理员；新环境使用 entraOnly 创建。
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
    // 先验证 Entra 连接，最后一步才关闭现有密码登录。
    authConfig: {
      passwordAuth: databaseAuthStage == 'entraOnly' ? 'Disabled' : 'Enabled'
      activeDirectoryAuth: 'Enabled'
      tenantId: tenant().tenantId
    }
  }
}

// 这里配置人工运维管理员；网站身份通过 SQL 映射为普通数据库角色。
resource entraAdministrator 'Microsoft.DBforPostgreSQL/flexibleServers/administrators@2024-08-01' = {
  parent: postgres
  name: postgresEntraAdminObjectId
  properties: {
    principalName: postgresEntraAdminName
    principalType: 'User'
    tenantId: tenant().tenantId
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
  // 服务器子资源也可能互斥，先完成管理员更新再更新数据库。
  dependsOn: [entraAdministrator]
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

// Key Vault 和旧秘密暂留；迁移后网站直接使用不含密码的连接信息。
resource settings 'Microsoft.Web/sites/config@2024-11-01' = {
  parent: app
  name: 'appsettings'
  properties: {
    // Production 关闭开发 CORS 和文档，只允许配置的静态站点来源。
    ASPNETCORE_ENVIRONMENT: 'Production'
    // 两个服务域名不同，后端精确允许前端 HTTPS 来源；这不是用户身份认证。
    Cors__FrontendOrigin: 'https://${frontendHostname}'
    // prepare 仅用于现有部署的过渡，最终阶段不读取 Key Vault。
    Database__Authentication: databaseAuthStage == 'prepare' ? 'Password' : 'ManagedIdentity'
    ConnectionStrings__Default: databaseAuthStage == 'prepare'
      ? '@Microsoft.KeyVault(SecretUri=${vault.properties.vaultUri}secrets/database-connection)'
      : 'Host=${postgres.properties.fullyQualifiedDomainName};Port=5432;Database=${databaseName};Username=ordkort_app;SSL Mode=VerifyFull'
    // 本地已经构建好前后端，Azure 接收 ZIP 后不再重新构建源码。
    SCM_DO_BUILD_DURING_DEPLOYMENT: 'false'
  }
  // SQL 角色授权是独立迁移步骤，不由 Bicep 自动执行。
  dependsOn: [database, entraAdministrator]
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
  // 避免防火墙与同一服务器的数据库/管理员更新并行。
  dependsOn: [database, entraAdministrator]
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


// GitHub 发布身份与网站连接数据库的运行身份分开，不需要客户端密码。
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

// 提供 SQL 身份映射需要的 Object ID，不输出密码或令牌。
output databaseIdentityObjectId string = app.identity.principalId
output databaseRoleName string = 'ordkort_app'
output databaseAuthStage string = databaseAuthStage
