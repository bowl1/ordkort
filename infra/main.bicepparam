// using 关联目标模板；此文件只提供输入值，不声明 Azure 资源。
using './main.bicep'

// 可以提交非敏感参数；管理员标识在执行命令时从终端环境读取。
// 资源实际名称还会拼接模板根据资源组 ID 计算的后缀。
param namePrefix = 'ordkort'
// 与现有 SWA 资源地区一致；同名资源不能通过部署迁移地区。
param staticWebAppLocation = 'eastus2'
// 网站使用 F1 免费层；数据库和 Key Vault 的费用及免费额度需分别核对。
param appServiceSku = 'F1'
param postgresSku = 'Standard_B1ms'
// 只读取管理员公开标识，不再输入或重设数据库密码。
param postgresEntraAdminObjectId = readEnvironmentVariable('ORDKORT_ENTRA_ADMIN_OBJECT_ID')
param postgresEntraAdminName = readEnvironmentVariable('ORDKORT_ENTRA_ADMIN_NAME')
// 最终默认无密码；现有部署迁移前必须显式设置 prepare，不能跳过 SQL 授权。
param databaseAuthStage = readEnvironmentVariable('ORDKORT_DB_AUTH_STAGE', 'entraOnly')

// 对外使用的前端域名；后端 CORS 只放行它。DNS 的 CNAME 需指向静态站点默认域名。
param frontendCustomDomain = 'learn-danish.bowen-dev.dk'

// 与 GitHub OIDC token 中的仓库名称一致；fork 后需明确改成自己的仓库。
param githubRepository = 'bowl1/ordkort'
// 永久 ID 来自 GitHub API/实际 OIDC 日志，不是密码；fork 后需同步修改。
param githubOwnerId = '174901566'
param githubRepositoryId = '1478651204'
