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
  assert.equal(template.parameters.postgresPassword.type.toLowerCase(), 'securestring')
  assert.equal(template.parameters.postgresPassword.defaultValue, undefined)
  const app = resource('Microsoft.Web/sites')
  assert.equal(app.properties.httpsOnly, true)
  assert.equal(app.properties.siteConfig.linuxFxVersion, 'DOTNETCORE|10.0')
  assert.equal(app.properties.siteConfig.minTlsVersion, '1.2')
  const settings = resource('Microsoft.Web/sites/config').properties
  assert.equal(settings.ASPNETCORE_ENVIRONMENT, 'Production')
  assert.match(settings.ConnectionStrings__Default, /SSL Mode=VerifyFull/)
  assert.equal(resource('Microsoft.Web/serverfarms').properties.reserved, true)
  assert.equal(resource('Microsoft.DBforPostgreSQL/flexibleServers').properties.version, '17')
  resource('Microsoft.DBforPostgreSQL/flexibleServers/databases')
  const firewall = resource('Microsoft.Resources/deployments')
  assert.match(JSON.stringify(firewall.properties.parameters), /possibleOutboundIpAddresses/)
  assert.match(JSON.stringify(firewall.dependsOn), /Microsoft.DBforPostgreSQL\/flexibleServers/)
  assert.match(JSON.stringify(firewall.dependsOn), /Microsoft.Web\/sites/)
  const rules = firewall.properties.template.resources
  const rule = (Array.isArray(rules) ? rules : Object.values(rules))[0]
  assert.equal(rule.type, 'Microsoft.DBforPostgreSQL/flexibleServers/firewallRules')
  assert.equal(rule.properties.startIpAddress, rule.properties.endIpAddress)
  assert.ok(rule.copy, 'Generate a rule for every application outbound IP')
  for (const [name, value] of Object.entries(template.outputs)) {
    assert.doesNotMatch(name, /password|connectionString/i)
    assert.doesNotMatch(JSON.stringify(value), /postgresPassword/)
  }
  // 示例参数也要能编译，测试密码仅在此子进程中使用，不是实际凭据。
  const result = spawnSync('az', ['bicep', 'build-params', '--file', 'infra/main.bicepparam', '--outfile', join(temporary, 'params.json')], {
    cwd: root, encoding: 'utf8', env: { ...process.env, ORDKORT_DB_PASSWORD: 'CompilationOnly-Example123!' },
  })
  assert.equal(result.status, 0, result.stderr || result.error?.message)
  console.log('Infrastructure compile and configuration checks passed (no Azure deployment).')
} finally {
  rmSync(temporary, { recursive: true, force: true })
}
