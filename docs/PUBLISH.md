# 本地发布包与云端前后端分离

当前云端部署结构：React → Azure Static Web Apps，.NET API → App Service。PostgreSQL 和 Key Vault 独立保留。

## 后端发布包

在仓库根目录执行：

```bash
node scripts/publish-app.mjs
```

输出 `artifacts/publish/`，包含后端 DLL、运行配置和 `Data/verbs.json`，不包含 `wwwroot` 或 React。脚本使用临时目录，成功后替换旧产物，防止混入之前整合部署的页面。

这个脚本只生成本地文件，不上传应用。后端只从 GitHub 的 **Deploy backend** 工作流发布：推送相关代码到 main，或在 Actions 中手动运行该工作流（选择 main）。不再提供本机手动上传后端的脚本或命令。

Bicep 初始化与资源更新不属于应用代码发布，仍由有权限的人员按 [infra/README.md](../infra/README.md) 执行。GitHub 部署工作流不需要数据库密码。

## 前端发布包

前端构建时必须使用后端的公开 HTTPS 根地址，不带 `/api`：

```bash
cd frontend
VITE_API_URL=https://YOUR-API.azurewebsites.net npm run build
npm run lint
```

`frontend/dist` 交给 Static Web Apps。`staticwebapp.config.json` 从 public 目录随构建复制，页面导航可回退到 index.html，缺失资源与 API 路径不回退成页面。GitHub 构建和部署步骤见 [infra/README.md](../infra/README.md)。不要把数据库密码放进任何 VITE_ 配置。

## 检查

```bash
dotnet build -c Release --warnaserror
dotnet test -c Release
python3 scripts/check-oidc-workflows.py
AZURE_CONFIG_DIR=/tmp/ordkort-azure-cli node scripts/check-infra.mjs
```

生产 CORS 测试验证只有配置的 HTTPS 前端来源可跨域访问；未配置时继续拒绝。FrontendHostingTests 验证即使存在 React 文件，后端也对页面和静态资源返回 404。实际云端迁移后还需检查前端页面、浏览器 GET/POST 预检及数据库功能。

## 数据库 Entra 认证

云端最终使用托管身份连接数据库，不通过 Key Vault 读取密码；本地 Password 模式不变。首次迁移必须按 [infra/README.md](../infra/README.md) 完成 prepare、SQL 身份注册/授权、发布新代码、managedIdentity 验证，最后 entraOnly。Bicep 不再接收 ORDKORT_DB_PASSWORD，改为管理员公开标识和迁移阶段；PR 预览也需要对应 Variables。不要直接跳到关闭密码或删除旧秘密。
