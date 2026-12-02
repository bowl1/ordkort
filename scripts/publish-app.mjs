import { spawnSync } from 'node:child_process'
import { cpSync, existsSync, mkdtempSync, rmSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { dirname, join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

// 后端独立打包；前端由自己的 GitHub 工作流构建和发布。
if (process.argv.length > 2) throw new Error('This script does not accept options')

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..')
const output = join(root, 'artifacts', 'publish')
const temporary = mkdtempSync(join(tmpdir(), 'ordkort-publish-'))

function run(command, args, cwd = root) {
  const result = spawnSync(command, args, { cwd, stdio: 'inherit' })
  if (result.error) throw result.error
  if (result.status !== 0) throw new Error(`${command} failed (${result.status})`)
}

try {
  run('dotnet', ['publish', 'src/Ordkort.Api', '-c', 'Release', '-o', temporary, '--nologo'])
  // 后端包排除旧前端文件，避免重新把页面上传到 App Service。
  rmSync(join(temporary, 'wwwroot'), { recursive: true, force: true })
  for (const file of ['Ordkort.Api.dll', 'Data/verbs.json']) {
    if (!existsSync(join(temporary, file))) throw new Error(`Missing published file: ${file}`)
  }
  // 构建成功后才替换旧发布包，避免失败时留下不完整的发布目录。
  rmSync(output, { recursive: true, force: true })
  cpSync(temporary, output, { recursive: true })
  console.log(`Published application: ${output}`)
} finally {
  rmSync(temporary, { recursive: true, force: true })
}
