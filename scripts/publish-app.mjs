import { spawnSync } from 'node:child_process'
import { cpSync, existsSync, mkdtempSync, rmSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { dirname, join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..')
const output = join(root, 'artifacts', 'publish')
const temporary = mkdtempSync(join(tmpdir(), 'ordkort-publish-'))

function run(command, args, cwd = root, env = process.env) {
  const result = spawnSync(command, args, { cwd, env, stdio: 'inherit' })
  if (result.error) throw result.error
  if (result.status !== 0) throw new Error(`${command} failed (${result.status})`)
}

try {
  // 显式覆盖本机 .env 的 API 地址，发布包始终通过同源 /api 请求。
  run('npm', ['ci'], join(root, 'frontend'))
  run('npm', ['run', 'build'], join(root, 'frontend'), { ...process.env, VITE_API_URL: '' })
  run('dotnet', ['publish', 'src/Ordkort.Api', '-c', 'Release', '-o', temporary, '--nologo'])
  cpSync(join(root, 'frontend', 'dist'), join(temporary, 'wwwroot'), { recursive: true })
  for (const file of ['Ordkort.Api.dll', 'Data/verbs.json', 'wwwroot/index.html']) {
    if (!existsSync(join(temporary, file))) throw new Error(`Missing published file: ${file}`)
  }
  // 构建成功后才替换旧发布包，避免失败时留下不完整的发布目录。
  rmSync(output, { recursive: true, force: true })
  cpSync(temporary, output, { recursive: true })
  console.log(`Published application: ${output}`)
} finally {
  rmSync(temporary, { recursive: true, force: true })
}
