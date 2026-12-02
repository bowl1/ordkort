"""本地检查工作流的身份与发布边界，不访问 GitHub 或 Azure；使用已有 PyYAML。"""
from pathlib import Path
import yaml

root = Path(__file__).resolve().parents[1]
for filename in ('frontend-deploy.yml', 'backend-deploy.yml'):
    path = root / '.github/workflows' / filename
    workflow = yaml.load(path.read_text(), Loader=yaml.BaseLoader)
    assert workflow['on']['push']['branches'] == ['main']
    assert 'pull_request' not in workflow['on']
    permissions = workflow['permissions']
    assert permissions['id-token'] == 'write'
    assert permissions['contents'] == 'read'
    job = workflow['jobs']['deploy']
    steps = job['steps']
    login = next(i for i, step in enumerate(steps) if step.get('uses', '').startswith('azure/login@'))
    assert 'client-id' in steps[login]['with']
    assert 'tenant-id' in steps[login]['with']
    assert 'subscription-id' in steps[login]['with']
    assert 'creds' not in steps[login]['with']
    text = path.read_text()
    assert 'secrets.AZURE_STATIC_WEB_APPS_API_TOKEN' not in text
    assert 'publish-profile' not in text and 'AZURE_CREDENTIALS' not in text
    if filename.startswith('frontend'):
        token = next(i for i, step in enumerate(steps) if 'az staticwebapp secrets list' in step.get('run', ''))
        deploy = next(i for i, step in enumerate(steps) if step.get('uses', '').startswith('Azure/static-web-apps-deploy@'))
        assert login < token < deploy
        assert '::add-mask::' in steps[token]['run']
        assert steps[deploy]['with']['azure_static_web_apps_api_token'] == '${{ steps.deployment-token.outputs.token }}'
        assert steps[deploy]['with']['app_location'] == 'frontend/dist'
        assert steps[deploy]['with']['skip_app_build'] == 'true'
    else:
        deploy = next(i for i, step in enumerate(steps) if 'az webapp deploy' in step.get('run', ''))
        assert login < deploy
        assert any('dotnet test' in step.get('run', '') for step in steps[:login])
        assert any('node scripts/publish-app.mjs' == step.get('run', '').strip() for step in steps[:login])
        assert '--clean true' in steps[deploy]['run']
print('OIDC workflow checks passed locally; no cloud actions executed.')
