"""检查 PR 预览的权限和凭据边界，不连接云端。"""
from pathlib import Path
import yaml

root = Path(__file__).resolve().parents[1]
w = yaml.load((root / '.github/workflows/infra-preview.yml').read_text(), Loader=yaml.BaseLoader)
assert 'pull_request' in w['on'] and 'pull_request_target' not in w['on']
assert w['permissions'] == {'contents': 'read'}
p = w['jobs']['preview']
assert 'head.repo.full_name == github.repository' in p['if']
assert p['permissions'] == {'contents': 'read', 'id-token': 'write'}
text = str(p)
assert 'vars.AZURE_PREVIEW_CLIENT_ID' in text
assert '--validation-level ProviderNoRbac' in text
assert '--result-format ResourceIdOnly' in text
assert 'ORDKORT_DB_PASSWORD' not in text
assert 'vars.POSTGRES_ENTRA_ADMIN_OBJECT_ID' in text
assert 'vars.POSTGRES_ENTRA_ADMIN_NAME' in text
assert 'vars.DATABASE_AUTH_STAGE' in text
assert 'deployment group create' not in text
assert 'secrets.' not in text and 'keyvault secret' not in text
assert 'persist-credentials' in text
c = w['jobs']['comment']
assert c['permissions'] == {'pull-requests': 'write'}
assert 'id-token' not in str(c)
assert 'actions/checkout' not in str(c)
assert 'updateComment' in str(c) and 'createComment' in str(c)
assert 'github.event.pull_request.head.sha' in str(c)
assert 'changes' in text and 'resourceId' in text and 'changeType' in text
print('PR preview workflow boundaries passed.')

# 运行真实评论脚本，模拟 GitHub API，覆盖首次评论、更新和失败分支。
import json
import subprocess
script = c['steps'][0]['with']['script']
harness = r'''
const fs = require('node:fs');
const assert = require('node:assert/strict');
const script = JSON.parse(fs.readFileSync(0, 'utf8'));
const run = new (Object.getPrototypeOf(async function(){}).constructor)('github', 'context', script);
(async () => {
  for (const [status, existing] of [['success', false], ['success', true], ['failure', true]]) {
    process.env.HEAD_SHA = 'abc123';
    process.env.COMPILE_STATUS = 'success';
    process.env.PREVIEW_STATUS = status;
    process.env.PREVIEW_SUMMARY = JSON.stringify({total: 1, changes: [{changeType: 'Modify', resourceId: '<script>|`\nresource'}]});
    let called;
    const record = kind => async args => { called = {kind, ...args}; };
    const github = {
      paginate: async () => existing ? [{id: 42, user: {type: 'Bot'}, body: '<!-- ordkort-infra-preview -->old'}] : [],
      rest: {issues: {listComments: () => {}, createComment: record('create'), updateComment: record('update')}}
    };
    await run(github, {repo: {owner: 'example', repo: 'app'}, issue: {number: 7}, serverUrl: 'https://github.com', runId: 99});
    assert.equal(called.kind, existing ? 'update' : 'create');
    assert.ok(called.body.includes('abc123'));
    assert.ok(!called.body.includes('<script>'));
    if (status === 'failure') assert.ok(called.body.includes('Preview failed'));
    else assert.ok(called.body.includes('Modify'));
  }
})().catch(error => { console.error(error); process.exit(1); });
'''
subprocess.run(['node', '-e', harness], input=json.dumps(script), text=True, check=True)
print('PR comment creation/update/failure and escaping checks passed.')
