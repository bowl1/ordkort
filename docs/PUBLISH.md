# 本地整合发布包

React 构建后的 HTML、JavaScript 和 CSS 位于发布包的 `wwwroot`，由 ASP.NET Core 提供。浏览器使用同源 `/api/...`，Production 不需要启用跨域策略。此步骤只准备本地文件，不创建 Azure 资源。

## 构建

需要 Node.js、npm 和 .NET 10 SDK。在仓库根目录执行：

```bash
node scripts/publish-app.mjs
```

脚本执行 `npm ci`、前端构建和 Release `dotnet publish`，最终输出 `artifacts/publish/`。目录已忽略，不提交。脚本显式设置空的 `VITE_API_URL`，防止本机 frontend/.env 中的 localhost 地址进入云端发布包；Compose 的独立 API 地址配置仍可使用。

```text
artifacts/publish/
├── Ordkort.Api.dll
├── Ordkort.Api.runtimeconfig.json
├── Data/verbs.json
└── wwwroot/
    ├── index.html
    └── assets/
```

## 本地运行发布结果

先在当前终端设置 `ConnectionStrings__Default`，指向可用的 PostgreSQL（本机 Compose 数据库使用 5433）。不要将密码写进提交文件。运行时工作目录必须是发布目录：

```bash
cd artifacts/publish
ASPNETCORE_ENVIRONMENT=Production dotnet Ordkort.Api.dll --urls http://localhost:5052
```

浏览器访问 http://localhost:5052 。前端页面和 API 均使用此地址。应用沿用启动迁移和幂等初始化；连接现有数据库会保留词库及复习进度。通过界面提交复习会写入配置的数据库。

页面路由可以回退到 index.html；未知 `/api`、`/assets`、`/scalar`、`/openapi` 路径和缺失文件返回 404，而不是 HTML。Production 不暴露 Scalar/OpenAPI，现有 API 路由和错误码保持原有行为。

## 验证

```bash
dotnet build -c Release --warnaserror
dotnet test -c Release
npm --prefix frontend run build
npm --prefix frontend run lint
```

`FrontendHostingTests` 使用临时静态文件验证 Production 下的页面、资源和 404 行为。真实发布包还应验证首页、首页引用的资源、`/health` 与 `/api/decks`。

Bicep 模板和 CLI 部署步骤见 [infra/README.md](../infra/README.md)。先创建 App Service 和托管 PostgreSQL，再上传此目录的内容。当前没有执行云端部署。
