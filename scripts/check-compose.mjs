// Compose 集成检查：只读取数据，不提交评分或清空数据库。
// 先运行 docker compose up -d --build --wait，再执行本脚本。
import assert from 'node:assert/strict'
import { execFileSync } from 'node:child_process'

const running = execFileSync('docker', ['compose', 'ps', '--services', '--status', 'running'], {
  encoding: 'utf8',
}).trim().split(/\r?\n/)
for (const service of ['postgres', 'api', 'frontend']) {
  assert.ok(running.includes(service), `${service} service is not running in Compose`)
}

const apiUrl = 'http://localhost:5051'
const frontendUrl = 'http://localhost:5173'
async function get(path) {
  const response = await fetch(`${apiUrl}${path}`)
  assert.equal(response.status, 200, path)
  return response.json()
}

const health = await fetch(`${apiUrl}/health`)
assert.equal(health.status, 200)
const decks = await get('/api/decks')
const stats = await get('/api/stats')
assert.equal(decks.length, 6)
assert.equal(stats.totalCards, 515)
const cards = await get(`/api/decks/${decks[0].id}/cards`)
assert.ok(cards[0].example && cards[0].usage && cards[0].pronunciationText)

const page = await fetch(frontendUrl)
assert.equal(page.status, 200)
const html = await page.text()
assert.ok(html.includes('Ordkort'))
// 检查的是构建后的静态文件，而不是本机另一个 Vite 开发服务器。
assert.ok(!html.includes('/src/main.tsx'))
const asset = html.match(/src="([^\"]+\.js)"/)
assert.ok(asset, 'Built frontend JavaScript was not found')
const bundle = await fetch(new URL(asset[1], frontendUrl))
assert.equal(bundle.status, 200)
assert.ok((await bundle.text()).includes(apiUrl), 'Frontend API address is incorrect')

const cors = await fetch(`${apiUrl}/api/decks`, { headers: { Origin: frontendUrl } })
assert.equal(cors.headers.get('access-control-allow-origin'), frontendUrl)
// 容器之间使用服务名，而不是把容器内 localhost 误当作另一个容器。
execFileSync('docker', ['compose', 'exec', '-T', 'frontend', 'wget', '-q', '-O', '/dev/null', 'http://api:8080/health'])
console.log('Compose check passed: all three services, built frontend, API, database, vocabulary and CORS are connected.')
