import assert from 'node:assert/strict'
import { spawnSync } from 'node:child_process'
import { chmodSync, copyFileSync, existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { dirname, join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..')
const script = join(root, 'scripts/deploy-azure.sh')
assert.ok(existsSync(script), 'Deployment script does not exist yet')
const temporary = mkdtempSync(join(tmpdir(), 'ordkort-deploy-check-'))
try {
  // 复制到临时项目，所有外部命令都替换成假的程序，绝不访问 Azure。
  for (const path of ['scripts', 'infra', 'artifacts/publish', 'bin']) mkdirSync(join(temporary, path), { recursive: true })
  copyFileSync(script, join(temporary, 'scripts/deploy-azure.sh'))
  writeFileSync(join(temporary, 'infra/main.bicepparam'), '// mock')
  writeFileSync(join(temporary, 'artifacts/publish/Ordkort.Api.dll'), 'mock')
  for (const command of ['az', 'node', 'zip', 'npm', 'dotnet']) {
    const body = command === 'az' ? `
case "$*" in
  "account show "*) echo 'test-subscription' ;;
  "group show "*) echo 'northeurope' ;;
  "deployment group show "*)
    case "$*" in *appName*) echo 'test-app';; *appUrl*) echo 'https://test-app.azurewebsites.net';; esac ;;
  "bicep version") exit 0 ;;
  "deployment group what-if "*) if [ "\${FAIL_PREVIEW:-}" = 1 ]; then exit 19; fi ;;
  "deployment group create "*) if [ "\${FAIL_INFRA:-}" = 1 ]; then exit 21; fi ;;
  "webapp deploy "*) if [ "\${FAIL_UPLOAD:-}" = 1 ]; then exit 23; fi ;;
  *) echo 'Unexpected Azure command' >&2; exit 99 ;;
esac` : command === 'node' ? 'if [ "${FAIL_BUILD:-}" = 1 ]; then exit 17; fi' : 'exit 0'
    const mock = join(temporary, 'bin', command)
    writeFileSync(mock, `#!/bin/bash\nprintf '%s\\n' '${command}'" $*" >> "$MOCK_LOG"\n${body}\n`)
    chmodSync(mock, 0o755)
  }
  function run(args, input = '', extra = {}) {
    const log = join(temporary, 'commands.log')
    writeFileSync(log, '')
    const result = spawnSync('/bin/bash', [join(temporary, 'scripts/deploy-azure.sh'), ...args], {
      cwd: tmpdir(), input, encoding: 'utf8',
      env: { ...process.env, PATH: `${join(temporary, 'bin')}:${process.env.PATH}`, MOCK_LOG: log,
        ORDKORT_DB_PASSWORD: 'MockPasswordOnly123!', ...extra },
    })
    assert.doesNotMatch(result.stdout + result.stderr + readFileSync(log, 'utf8'), /MockPasswordOnly123!/)
    return { ...result, commands: readFileSync(log, 'utf8') }
  }
  let result = run(['--help'])
  assert.equal(result.status, 0)
  assert.equal(result.commands, '')
  result = run([], 'yes\n')
  assert.equal(result.status, 0, result.stderr)
  assert.match(result.commands, /webapp deploy/)
  assert.match(result.commands, /node scripts\/publish-app.mjs --api-only/)
  assert.match(result.commands, /--type zip --clean true/)
  assert.doesNotMatch(result.commands, /deployment group (create|what-if)/)
  assert.match(result.commands, /--subscription test-subscription/)
  result = run([], 'no\n')
  assert.equal(result.status, 0)
  assert.doesNotMatch(result.commands, /webapp deploy/)
  result = run(['--infra'], 'yes\n')
  assert.equal(result.status, 0, result.stderr)
  assert.ok(result.commands.indexOf('deployment group what-if') < result.commands.indexOf('deployment group create'))
  assert.ok(result.commands.indexOf('deployment group create') < result.commands.indexOf('webapp deploy'))
  result = run(['--infra'], 'no\n')
  assert.equal(result.status, 0)
  assert.doesNotMatch(result.commands, /deployment group create|webapp deploy/)
  result = run([], 'yes\n', { FAIL_BUILD: '1' })
  assert.notEqual(result.status, 0)
  assert.doesNotMatch(result.commands, /webapp deploy/)
  result = run([], 'yes\n', { FAIL_UPLOAD: '1' })
  assert.notEqual(result.status, 0)
  assert.doesNotMatch(result.stdout, /Deployment completed/)
  result = run(['--infra'], 'yes\n', { FAIL_PREVIEW: '1' })
  assert.notEqual(result.status, 0)
  assert.doesNotMatch(result.commands, /deployment group create|webapp deploy/)
  result = run(['--infra'], 'yes\n', { FAIL_INFRA: '1' })
  assert.notEqual(result.status, 0)
  assert.doesNotMatch(result.commands, /webapp deploy|node /)
  result = run(['--infra'], '\n', { ORDKORT_DB_PASSWORD: '' })
  assert.notEqual(result.status, 0)
  assert.doesNotMatch(result.commands, /deployment group create|webapp deploy/)
  result = run([], 'yes\n', { AZURE_SUBSCRIPTION_ID: 'explicit-subscription' })
  assert.equal(result.status, 0, result.stderr)
  assert.doesNotMatch(result.commands, /account show/)
  assert.match(result.commands, /--subscription explicit-subscription/)
  result = run(['--unknown'])
  assert.notEqual(result.status, 0)
  assert.equal(result.commands, '')
  console.log('Deployment script checks passed using mocks only; no Azure operations executed.')
} finally {
  rmSync(temporary, { recursive: true, force: true })
}
