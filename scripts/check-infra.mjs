import assert from 'node:assert/strict'
import { spawnSync } from 'node:child_process'
import { mkdtempSync, readFileSync, rmSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { dirname, join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..')
const temporary = mkdtempSync(join(tmpdir(), 'ordkort-infra-check-'))

function compile(args) {
  const result = spawnSync('az', ['bicep', ...args], { cwd: root, encoding: 'utf8' })
  assert.equal(result.status, 0, result.stderr || result.error?.message)
}

try {
  // 编译真实模板后检查部署契约，不需要 Azure 登录或付费资源。
  const output = join(temporary, 'main.json')
  compile(['build', '--file', 'infra/main.bicep', '--outfile', output])
  const template = JSON.parse(readFileSync(output, 'utf8'))
  const resources = Array.isArray(template.resources) ? template.resources : Object.values(template.resources)
  const resource = (type) => {
    const found = resources.find((item) => item.type === type)
    assert.ok(found, `Missing resource: ${type}`)
    return found
  }
  assert.equal(template.parameters.postgresPassword, undefined)
  // 免费规格必须同时调整层级和常驻配置，避免只换参数仍部署付费计划。
  assert.equal(template.parameters.appServiceSku.defaultValue, 'F1')
  assert.deepEqual(template.parameters.appServiceSku.allowedValues, ['F1'])
  const plan = resource('Microsoft.Web/serverfarms')
  assert.equal(plan.sku.name, "[parameters('appServiceSku')]")
  assert.equal(plan.sku.tier, 'Free')
  assert.equal(plan.sku.capacity, undefined)
  const frontend = resource('Microsoft.Web/staticSites')
  assert.equal(frontend.sku.name, 'Free')
  assert.match(template.outputs.frontendUrl.value, /Microsoft.Web\/staticSites/)
  const app = resource('Microsoft.Web/sites')
  assert.equal(app.properties.siteConfig.alwaysOn, false)
  assert.equal(app.properties.httpsOnly, true)
  assert.equal(app.properties.siteConfig.linuxFxVersion, 'DOTNETCORE|10.0')
  assert.equal(app.properties.siteConfig.minTlsVersion, '1.2')
  const settings = resource('Microsoft.Web/sites/config').properties
  assert.equal(settings.ASPNETCORE_ENVIRONMENT, 'Production')
  // 有自定义域名时 CORS 只放行它；未配置时回退到静态站点默认域名，仍是单一精确来源。
  assert.match(settings.Cors__FrontendOrigin, /https:/)
  assert.match(settings.Cors__FrontendOrigin, /frontendCustomDomain/)
  assert.match(settings.Cors__FrontendOrigin, /Microsoft.Web\/staticSites.*defaultHostname/)
  assert.doesNotMatch(settings.Cors__FrontendOrigin, /\*/)
  assert.equal(template.parameters.frontendCustomDomain.defaultValue, '')
  const customDomain = resource('Microsoft.Web/staticSites/customDomains')
  assert.match(customDomain.condition, /frontendCustomDomain/)
  assert.match(customDomain.name, /frontendCustomDomain/)
  assert.equal(customDomain.properties.validationMethod, 'cname-delegation')
  assert.match(template.outputs.frontendUrl.value, /frontendCustomDomain/)
  // 准备阶段保留旧引用；实际切换后只保存无密码连接字符串。
  assert.match(settings.ConnectionStrings__Default, /databaseAuthStage/)
  assert.match(settings.ConnectionStrings__Default, /ordkort_app/)
  assert.match(settings.ConnectionStrings__Default, /SSL Mode=VerifyFull/)
  assert.doesNotMatch(settings.ConnectionStrings__Default, /Password=|postgresPassword/)
  assert.match(settings.Database__Authentication, /ManagedIdentity/)
  assert.equal(app.identity.type, 'SystemAssigned')
  const vault = resource('Microsoft.KeyVault/vaults')
  assert.equal(vault.properties.enablePurgeProtection, true)
  assert.ok(!resources.some(item => item.type === 'Microsoft.KeyVault/vaults/secrets'))
  assert.ok(!resources.some(item => item.type === 'Microsoft.Authorization/roleAssignments' &&
    item.scope?.includes('Microsoft.KeyVault/vaults')))
  const postgres = resource('Microsoft.DBforPostgreSQL/flexibleServers')
  assert.equal(postgres.properties.authConfig.activeDirectoryAuth, 'Enabled')
  assert.match(postgres.properties.authConfig.passwordAuth, /entraOnly/)
  assert.equal(postgres.properties.administratorLoginPassword, undefined)
  assert.equal(postgres.properties.administratorLogin, undefined)
  assert.equal(template.parameters.databaseAuthStage.defaultValue, 'entraOnly')
  assert.deepEqual(template.parameters.databaseAuthStage.allowedValues, ['prepare', 'managedIdentity', 'entraOnly'])
  const administrator = resource('Microsoft.DBforPostgreSQL/flexibleServers/administrators')
  assert.match(administrator.name, /postgresEntraAdminObjectId/)
  assert.equal(administrator.properties.principalType, 'User')
  assert.ok(template.outputs.databaseIdentityObjectId)

  assert.equal(resource('Microsoft.Web/serverfarms').properties.reserved, true)
  assert.equal(resource('Microsoft.DBforPostgreSQL/flexibleServers').properties.version, '17')
  resource('Microsoft.DBforPostgreSQL/flexibleServers/databases')
  const firewall = resource('Microsoft.Resources/deployments')
  assert.match(JSON.stringify(firewall.properties.parameters), /possibleOutboundIpAddresses/)
  assert.match(JSON.stringify(firewall.dependsOn), /Microsoft.DBforPostgreSQL\/flexibleServers/)
  assert.match(JSON.stringify(firewall.dependsOn), /Microsoft.Web\/sites/)
  assert.match(JSON.stringify(firewall.dependsOn), /Microsoft.DBforPostgreSQL\/flexibleServers\/administrators/)
  assert.match(JSON.stringify(firewall.dependsOn), /Microsoft.DBforPostgreSQL\/flexibleServers\/databases/)
  assert.match(JSON.stringify(resource('Microsoft.DBforPostgreSQL/flexibleServers/databases').dependsOn),
    /Microsoft.DBforPostgreSQL\/flexibleServers\/administrators/)
  const rules = firewall.properties.template.resources
  const rule = (Array.isArray(rules) ? rules : Object.values(rules))[0]
  assert.equal(rule.type, 'Microsoft.DBforPostgreSQL/flexibleServers/firewallRules')
  assert.equal(rule.properties.startIpAddress, rule.properties.endIpAddress)
  assert.ok(rule.copy, 'Generate a rule for every application outbound IP')
  assert.equal(rule.copy.mode, 'serial')
  assert.equal(rule.copy.batchSize, 1)
  // GitHub 部署身份只信任指定仓库的 main 分支，不直接授予数据库/Key Vault 权限。
  resource('Microsoft.ManagedIdentity/userAssignedIdentities')
  assert.equal(template.parameters.githubOwnerId.defaultValue, '174901566')
  assert.equal(template.parameters.githubRepositoryId.defaultValue, '1478651204')
  assert.match(template.variables.githubOidcRepository, /githubOwnerId/)
  assert.match(template.variables.githubOidcRepository, /githubRepositoryId/)
  assert.match(template.variables.githubOidcRepository, /@/)
  const federation = resource('Microsoft.ManagedIdentity/userAssignedIdentities/federatedIdentityCredentials')
  assert.equal(federation.properties.issuer, 'https://token.actions.githubusercontent.com')
  assert.deepEqual(federation.properties.audiences, ['api://AzureADTokenExchange'])
  assert.match(federation.properties.subject, /repo:.*:ref:refs\/heads\/main/)
  assert.match(federation.properties.subject, /githubOidcRepository/)
  const deploymentRoles = resources.filter((item) => item.type === 'Microsoft.Authorization/roleAssignments' &&
    item.properties.principalId.includes('Microsoft.ManagedIdentity/userAssignedIdentities'))
  assert.equal(deploymentRoles.length, 3)
  assert.ok(deploymentRoles.some((item) => item.scope?.includes('Microsoft.Web/sites') &&
    item.properties.roleDefinitionId.includes('de139f84-1756-47ae-9be6-808fbbe84772')))
  assert.ok(deploymentRoles.some((item) => item.scope?.includes('Microsoft.Web/staticSites') &&
    item.properties.roleDefinitionId.includes('b24988ac-6180-42a0-ab88-20f7382dd24c')))
  // 预览身份只能读取资源和调用预览/验证，不能部署或读取数据面秘密。
  const previewRole = resource('Microsoft.Authorization/roleDefinitions')
  assert.deepEqual(previewRole.properties.permissions[0].actions,
    ['*/read', 'Microsoft.Resources/deployments/whatIf/action', 'Microsoft.Resources/deployments/validate/action'])
  assert.deepEqual(previewRole.properties.permissions[0].dataActions, [])
  assert.ok(resources.some((item) => item.type.endsWith('/federatedIdentityCredentials') &&
    /repo:.*:pull_request/.test(item.properties.subject) && /githubOidcRepository/.test(item.properties.subject)))
  assert.deepEqual(previewRole.properties.assignableScopes, ['[resourceGroup().id]'])
  const previewAssignment = resources.find((item) => item.type === 'Microsoft.Authorization/roleAssignments' &&
    item.properties.principalId.includes('-preview-'))
  assert.ok(previewAssignment)
  assert.match(previewAssignment.properties.roleDefinitionId, /ordkort-infrastructure-preview/)
  assert.ok(!previewAssignment.scope, 'Preview assignment stays at the template resource-group scope')
  assert.ok(template.outputs.previewClientId)
  for (const [name, value] of Object.entries(template.outputs)) {
    assert.doesNotMatch(name, /password|connectionString/i)
    assert.doesNotMatch(JSON.stringify(value), /postgresPassword/)
  }
  // 示例参数使用虚构管理员标识编译，不需要数据库密码或云端登录。
  const result = spawnSync('az', ['bicep', 'build-params', '--file', 'infra/main.bicepparam', '--outfile', join(temporary, 'params.json')], {
    cwd: root, encoding: 'utf8', env: { ...process.env, ORDKORT_ENTRA_ADMIN_OBJECT_ID: '11111111-1111-1111-1111-111111111111', ORDKORT_ENTRA_ADMIN_NAME: 'preview@example.invalid', ORDKORT_DB_AUTH_STAGE: 'entraOnly' },
  })
  assert.equal(result.status, 0, result.stderr || result.error?.message)
  const parameters = JSON.parse(readFileSync(join(temporary, 'params.json'), 'utf8'))
  assert.equal(parameters.parameters.appServiceSku.value, 'F1')
  assert.equal(template.parameters.staticWebAppLocation.defaultValue, 'eastus2')
  assert.equal(parameters.parameters.staticWebAppLocation.value, 'eastus2')
  assert.equal(parameters.parameters.frontendCustomDomain.value, 'learn-danish.bowen-dev.dk')
  assert.equal(parameters.parameters.githubRepository.value, 'bowl1/ordkort')
  assert.equal(parameters.parameters.githubOwnerId.value, '174901566')
  assert.equal(parameters.parameters.githubRepositoryId.value, '1478651204')
  assert.equal(parameters.parameters.databaseAuthStage.value, 'entraOnly')
  console.log('Infrastructure compile and configuration checks passed (no Azure deployment).')
} finally {
  rmSync(temporary, { recursive: true, force: true })
}
