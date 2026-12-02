# Azure App Service 部署

本模板为 Ordkort 创建 Static Web Apps Free（React 前端）、Linux App Service（.NET API）、Azure Database for PostgreSQL Flexible Server 和 Azure Key Vault。前端由 GitHub Actions 发布，后端部署包来自 `artifacts/publish/`。后端 ZIP 使用 clean 发布以移除旧 React 文件；数据库和 Key Vault 不在应用文件目录中。

## 文件和资源

| 文件 | 作用 |
| --- | --- |
| `main.bicep` | Static Web Apps、App Service Plan、.NET 10 API、PostgreSQL 17、ordkort 数据库、Key Vault、托管身份和只读授权 |
| `main.bicepparam` | 名称、规格、管理员公开标识与迁移阶段 |
| `postgres-firewall.bicep` | 根据网站的可能出口 IP，为数据库逐个创建防火墙规则 |

`param` 是部署时输入，`resource` 声明需要的 Azure 资源，`output` 返回非敏感部署结果。`module` 把防火墙规则拆成一个子部署：网站建好后才知道出口 IP，子部署收到这些地址后才能确定规则数量。

前端使用 Static Web Apps Free，资源地区默认 eastus2，可通过 staticWebAppLocation 单独指定（可选 centralus、eastus2、westus2、westeurope、eastasia；不含 northeurope，当前订阅的 westeurope 不接受新资源），已有后端/数据库地区保持原样。该地区只存放资源管理信息，页面由全球边缘节点分发，浏览器直接访问后端 API。后端默认配置是 App Service F1（Free，共享计算资源）、PostgreSQL Standard_B1ms、32 GiB 存储和 7 天备份，无高可用。模板只允许网站选择 F1，关闭 Always On，并省略专用实例数量配置。健康检查路径 /health 继续保留，但 F1 不支持扩展实例来实现故障切换。

F1 每天有 60 分钟 CPU 用量额度，不是网站只能访问一小时；空闲后可能卸载，再次访问会有冷启动。它适合学习和演示，不承诺全天候可用。见 [Linux App Service 价格及配额](https://azure.microsoft.com/pricing/details/app-service/linux/)。

网站 F1 免费不代表整个方案免费：PostgreSQL 的计算、存储和备份是否免费取决于订阅资格及剩余额度；Key Vault 操作单独核对计费。部署前检查 [PostgreSQL 价格](https://azure.microsoft.com/pricing/details/postgresql/flexible-server/)，以及自己的免费服务使用情况。地区、规格和订阅配额是否可用仍需云端验证；模板不会自动降级或改用付费规格。

## 1. 本地检查

需要 Azure CLI、Bicep CLI、Node.js。首次现有环境迁移先阅读下方三阶段步骤；模板默认 entraOnly，不可直接用默认阶段更新旧网站。当前开发机的 Bicep 装在临时配置目录，因此本机验证使用：

```bash
AZURE_CONFIG_DIR=/tmp/ordkort-azure-cli node scripts/check-infra.mjs
```

其他环境可使用正常的 Azure CLI 配置：

```bash
az bicep install
node scripts/check-infra.mjs
```

检查会编译模板和示例参数，验证运行时、HTTPS、数据库 Entra 配置、无密码 TLS 连接、防火墙和托管身份权限；不登录 Azure、不创建资源。编译结果只保存在临时目录，验证结束后删除。参数编译使用明确的虚构测试值。

参数中没有密码；实际部署让 CLI 直接读取参数文件。管理员 Object ID 和用户名属于公开配置。

## 2. 准备订阅和 Entra 管理员

以下为 Bash 命令。管理员必须是当前租户的用户，不要填 GitHub 部署身份或网站身份。

```bash
az login
az account show --query '{name:name,id:id}' --output json
export ORDKORT_ENTRA_ADMIN_OBJECT_ID=$(az ad signed-in-user show --query id --output tsv)
export ORDKORT_ENTRA_ADMIN_NAME=$(az ad signed-in-user show --query userPrincipalName --output tsv)
export ORDKORT_DB_AUTH_STAGE=prepare
```

使用现有 rg-ordkort、资源名称和地区。部署者需要资源创建、roleAssignments/write、roleDefinitions/write 权限；单独 Contributor 不够。模板不再接收数据库密码；prepare 仅保留现有网站的旧 Key Vault 引用，不会重设数据库密码。新建环境没有旧密码账号，应使用 entraOnly，并在首次业务启动前完成数据库角色授权。

## 3. 预览，然后创建或更新基础设施

以下命令会操作 Azure：`group create` 创建资源组；`what-if` 预览变化；`deployment group create` 真正创建或更新付费资源。本文只提供命令，当前任务没有执行它们。

```bash
# 现有资源组不需要重新创建；新环境才运行 az group create。
az deployment group what-if \
  --resource-group rg-ordkort \
  --parameters infra/main.bicepparam

az deployment group create \
  --name ordkort-infrastructure \
  --resource-group rg-ordkort \
  --parameters infra/main.bicepparam


```

参数文件中的 `using` 已关联模板，不需要再传 `--template-file`。地区默认与资源组一致。不要为实际账号随意更改资源组名称或名称前缀：它们影响生成的资源名称，可能创建另一套资源。

数据库有公网端点，但防火墙只放行 App Service 的可能出口 IP，不使用“允许所有 Azure 服务”的 0.0.0.0 规则，也不开放所有互联网地址。出口 IP 可能被其他应用共享，因此这不是应用身份验证；数据库仍要求 Entra 身份及 TLS（prepare/managedIdentity 过渡阶段保留旧密码登录）。当前电脑不能直接连接云端数据库，需要诊断时再明确添加自己的 IP。

更换 App Service Plan、重建网站等操作可能改变出口 IP，需要重新部署规则并核对数据库防火墙，删除过时规则。增量部署不会自动清理不再声明的旧规则。

## 4. 从 GitHub 发布应用

前后端都只由 GitHub Actions 发布：

| 应用 | 工作流 | 触发方式 |
| --- | --- | --- |
| React 前端 | Deploy frontend | main 的前端改动，或 Actions 手动运行 |
| .NET API | Deploy backend | main 的后端/测试/打包配置改动，或 Actions 手动运行 |

首次发布前先完成下方 OIDC 身份及 GitHub Variables 配置。需要重新发布时，在 GitHub → Actions 选择对应工作流 → Run workflow → main，不在本机运行上传命令。

后端工作流自动构建、测试、API-only 打包和上传；前端工作流构建并上传 dist。首次后端启动仍执行已有数据库迁移和词表导入，本地进度不会自动迁移，当前所有访问者仍共享进度。Bicep 创建基础设施，不能代替应用代码发布。

## 前端 GitHub 自动部署与首次迁移顺序

当前仓库的 frontend-deploy.yml 和 backend-deploy.yml 分别发布前后端。两者使用 azure/login 的 OIDC 登录，不需要 SWA CLI、GitHub PAT、客户端密码或发布配置文件。SWA 的上传接口仍使用部署令牌，但只在 OIDC 登录后读取到运行中工作流，立即屏蔽，不长期保存在 GitHub Secrets 中。Bicep 保留 provider: Custom 的令牌上传模式，不把它伪称为纯 OIDC 上传；OIDC 负责 Azure 管理端的身份认证。不要同时在 Portal 生成另一份发布工作流，以免重复部署。

迁移应按以下顺序执行，当前修改没有替你执行任何云操作：

1. 将这个任务的代码合并到自己的 GitHub 仓库主分支；当前 remote 指向 bowl1/ordkort，OIDC 默认信任该仓库的 main 分支；使用其他仓库时先修改 infra/main.bicepparam 的 githubRepository、githubOwnerId 和 githubRepositoryId。首次未配置 Variables 或联合身份时工作流会失败，配置后可手动重跑。工作流仅监听 main 的 frontend/ 或自身变化，并支持手动运行；如果主分支名字不同，同时修改工作流触发分支和 Bicep 联合凭据中的 main。
2. 按前文第 2、3 节设置 Entra 管理员标识、运行 Bicep what-if 并创建/更新资源。Bicep 配置静态站点、后端来源和 OIDC 身份；此步骤不上传应用。不要更改资源组、名称前缀或已有资源地区。
3. 查询这次部署输出（下面都是公开地址/名称，不含秘密）：

```bash
az deployment group show \
  --resource-group rg-ordkort --name ordkort-infrastructure \
  --query properties.outputs --output json
```

4. 按下方 OIDC 一次性配置表设置 GitHub Variables。前端的 VITE_API_URL 使用输出的 appUrl（后端 HTTPS 根地址，不带 /api）。无需创建 AZURE_STATIC_WEB_APPS_API_TOKEN Secret，也不要手动复制部署令牌。
5. GitHub → Actions → Deploy frontend → Run workflow，或在配置完成后推送一次 frontend/ 改动。工作流用 Node 26 执行 npm ci、lint、build，然后上传预构建的 frontend/dist。
6. 打开输出的 frontendUrl，检查卡组、搜索和复习；浏览器 Network 中 API 请求应发往 appUrl，后端响应只允许这个前端来源。原 App Service 根地址不再提供 React 页面；更新书签。若 SWA 尚未上传内容，暂时看到平台默认页面属正常。

前端构建配置等价于 app_location=frontend、output_location=dist。工作流先显式构建，再用 skip_app_build=true 上传 frontend/dist；api_location 为空，因为后端不是 Azure Functions。没有关联 App Service 后端功能，不需要为此选择 SWA Standard。

生产 CORS 使用 `Cors__FrontendOrigin=https://<前端域名>`：`main.bicepparam` 设置了 `frontendCustomDomain`（当前 `learn-danish.bowen-dev.dk`）时用自定义域名，留空时用静态站点默认域名。后端只放行这一个来源，所以配置自定义域名后，从默认域名打开的页面无法调用 API，对外只发布自定义域名。只允许 GET/POST 与 Content-Type，不放开其他域名或跨域凭据；不会自动允许任意 azurestaticapps.net 域名或 PR 预览。GitHub 是部署来源，不是浏览器请求来源。CORS 不提供用户登录和进度隔离。

**自定义域名**：先在 DNS 服务商添加 CNAME，`<子域名>` 指向静态站点默认域名；再把域名填入 `frontendCustomDomain` 并部署 Bicep。Bicep 通过 `staticSites/customDomains`（cname-delegation 验证）绑定域名，Free 规格自动签发 HTTPS 证书，并同时更新后端 CORS。不要只在 Portal 里添加域名：那样后端 CORS 仍是旧域名，浏览器请求会被拦截，下一次部署 Bicep 也不会知道这个域名。

Static Web Apps Free 有独立限额；数据库和 Key Vault 的费用单独核对。前端失败可在 GitHub Actions 日志中排查，后端日志继续在 App Service 查看。资源组内的已创建数据库和秘密不应因前端构建失败而删除重建。

官方参考：[GitHub 来源创建静态站点](https://learn.microsoft.com/azure/static-web-apps/get-started-portal)、[预构建文件发布](https://learn.microsoft.com/azure/static-web-apps/build-configuration)、[SWA 配置文件](https://learn.microsoft.com/azure/static-web-apps/configuration)。

## 前后端 OIDC 自动部署的一次性配置

```text
GitHub main → 短期 OIDC token → Entra 联合身份 → Azure 登录
                                    ├→ 后端：Azure CLI 上传 API ZIP
                                    └→ 前端：运行时读取 SWA 令牌 → 上传 dist
```

Bicep 新增用户分配托管身份 githubDeployer，并建立信任：issuer 为 token.actions.githubusercontent.com，audience 为 api://AzureADTokenExchange，subject 为 repo:bowl1@174901566/ordkort@1478651204:ref:refs/heads/main。两个工作流都只从 main 发布，手动运行时也必须选 main；PR 或其他仓库不能使用这条信任。不要为了修复登录错误把信任放宽到任意仓库或分支。

部署身份在后端应用范围具有 Website Contributor，在静态站点范围具有 Contributor，不是订阅/资源组级 Contributor。它不负责创建基础设施，不直接获得 PostgreSQL 或 Key Vault 的权限。网站原有的系统分配身份仍负责读取 Key Vault；两种身份职责不同。

第一次仍需由有资源创建及角色分配权限的人员，按前文第 2、3 节执行 Bicep 资源初始化。它创建联合身份和授权，是之后工作流能够无密码登录的前提；不上传应用。普通代码发布只从 GitHub 工作流进行，不再次部署 Bicep，不需要数据库密码。

在 GitHub 仓库 Settings → Secrets and variables → Actions → Variables 中配置：

| Variable | Bicep 输出或值 |
| --- | --- |
| AZURE_CLIENT_ID | deploymentClientId |
| AZURE_TENANT_ID | deploymentTenantId |
| AZURE_SUBSCRIPTION_ID | deploymentSubscriptionId |
| AZURE_WEBAPP_NAME | appName |
| AZURE_STATIC_WEB_APP_NAME | frontendName |
| AZURE_RESOURCE_GROUP | rg-ordkort（未配置时也是这个默认值） |
| VITE_API_URL | appUrl，不带 /api |

这些都是公开标识或地址，不是密码。没有 AZURE_CREDENTIALS、发布配置文件或长期 SWA 令牌 Secret。若之前已保存旧的 SWA Secret，本工作流不再使用；确认新流程成功后可由你删除旧 Secret。

前端工作流在 Node 26 构建和检查后，通过 OIDC 登录，读取目标 SWA 的 apiKey，只在当前 job 中用 add-mask 屏蔽后传给官方发布动作。这个 apiKey 本身不是短期 OIDC token，只是没有长期保存到 GitHub；部署身份仍需读取该令牌的权限。不要把令牌作为日志、缓存或 artifact 上传。

后端工作流先执行 warning-free build、全部测试和 后端独立打包，全部成功才 OIDC 登录并运行 az webapp deploy；不需要发布配置文件。清理的是应用文件目录，不是 PostgreSQL 或 Key Vault。

首次授权传播可能延迟；如果 OIDC 登录失败，检查 repository/branch subject 和三个身份 ID。登录成功但部署返回 403，检查目标资源范围角色及传播状态。部署身份没有基础设施权限，工作流不应运行 Bicep 或重置数据库密码。

本地验证工作流需要现有 Python/PyYAML，只读取 YAML，不运行 Actions：`python3 scripts/check-oidc-workflows.py`。本次未安装任何新 npm/NuGet 包，也没有执行云端身份创建、角色分配、推送或部署；真实 OIDC 交换及发布仍需你配置 Variables 后在 GitHub 验证。

参考：[Azure Login OIDC](https://learn.microsoft.com/azure/developer/github/connect-from-azure-openid-connect)、[App Service GitHub 发布](https://learn.microsoft.com/azure/app-service/deploy-github-actions)、[SWA 发布动作参数](https://github.com/Azure/static-web-apps-deploy/blob/v1/action.yml)。

## Key Vault 迁移状态

prepare 阶段保留原有连接引用，managedIdentity/entraOnly 阶段后端不再读取 Key Vault。模板保留保管库，不再创建或更新数据库秘密，也不再声明网站的 Secrets User 角色。

增量部署不会自动删除旧秘密或旧角色授权。确认迁移成功后，再单独停用/删除 database-connection 秘密及网站读取授权；不要直接删除保管库或数据库。Key Vault 清除保护和软删除仍保留。本次代码修改不执行清理。

## 验证边界

本地编译和契约检查无法证明订阅配额、地区容量、实际网络连通性和网站启动均成功。云端 `what-if`、资源创建、上传、首次初始化及浏览器验证需在真正部署时完成。仓库已提供前后端 OIDC 发布工作流，但真实运行仍需验证；项目没有用户账号系统。

## 本地验证

本机保留构建与检查工具，但不提供应用上传入口：

```bash
node scripts/publish-app.mjs
python3 scripts/check-oidc-workflows.py
```

前者只生成后端文件；后者只读取工作流配置，不连接云端。本机手动发布脚本及其专用模拟测试已退役。

## 官方参考

- [Bicep 参数文件](https://learn.microsoft.com/azure/azure-resource-manager/bicep/parameter-files)
- [App Service .NET 10 部署](https://learn.microsoft.com/azure/app-service/quickstart-dotnetcore)
- [App Service 出口 IP](https://learn.microsoft.com/azure/app-service/overview-inbound-outbound-ips)
- [PostgreSQL 资源属性](https://learn.microsoft.com/azure/templates/microsoft.dbforpostgresql/2024-08-01/flexibleservers)
- [App Service ZIP 发布](https://learn.microsoft.com/azure/app-service/deploy-zip)

- [App Service Key Vault 引用](https://learn.microsoft.com/azure/app-service/app-service-key-vault-references)
- [Key Vault RBAC 权限](https://learn.microsoft.com/azure/key-vault/general/rbac-guide)

- [Always On 配置](https://learn.microsoft.com/azure/app-service/configure-common)
- [免费层健康检查限制](https://learn.microsoft.com/azure/app-service/monitor-instances-health-check#limitations)

## PR 基础设施预览（T6.1m）

修改 infra/ 或 infra-preview.yml 的 PR 会自动编译模板；本仓库分支面向 main 的 PR 还会生成 Azure what-if 资源摘要并更新同一条评论。fork PR 仅编译，不获得 Azure 身份或评论权限。正式发布仍只从 main 进行。

首次启用：

1. 按第 2、3 节配置 Entra 管理员标识后部署最新 Bicep。新增独立 preview 托管身份、PR 联合信任和资源组范围自定义角色。创建自定义角色还要求部署账号具备 Microsoft.Authorization/roleDefinitions/write（Owner 通常具备）。
2. 查询输出中的 previewClientId，把 value 填入 GitHub Repository Variable **AZURE_PREVIEW_CLIENT_ID**。复用现有 AZURE_TENANT_ID、AZURE_SUBSCRIPTION_ID、AZURE_RESOURCE_GROUP，勿使用发布身份的 client ID。
3. 将工作流合并到 main，创建基础设施变更 PR，查看 **Preview infrastructure** 检查和评论。GitHub 仓库/组织 Actions 策略需允许工作流申请 pull-requests:write；策略禁止时评论会失败。

预览身份权限相当于 Reader 加 whatIf/action、validate/action，不授予实际部署权限；使用 Azure CLI >= 2.76 的 ProviderNoRbac 模式。OIDC subject 只限定仓库 PR，本仓库具有写权限的成员属于信任范围；不使用 pull_request_target，也不执行 PR 中的 Shell/Python/Node 脚本。

GitHub 不需要数据库密码。编译阶段使用虚构管理员标识；真实 what-if 使用下方 Variables。what-if 只返回资源级变化，评论不会显示属性值。摘要不是完整属性 diff，不代表变更已部署，也不能验证真实密码、网络和正式部署权限。错误详情看 Actions 日志，失败评论不能当作无变化。首次身份授权有传播延迟。

本地检查（不访问 Azure/GitHub）：

```bash
python3 scripts/check-preview-workflow.py
node scripts/check-infra.mjs
```

检查覆盖工作流权限、fork 隔离、占位参数、评论创建/更新/失败与转义，以及编译后的身份信任和 Azure 角色。真实 OIDC、权限传播和 PR 评论需要首次配置后验证。

## OIDC 永久 ID subject（T6.1n）

GitHub 当前仓库实际发送的 PR subject 是 `repo:bowl1@174901566/ordkort@1478651204:pull_request`。main 发布使用相同仓库前缀和 `:ref:refs/heads/main` 后缀。Azure 联合凭据必须精确匹配；旧的不带 ID 格式会报 AADSTS700213，即使 Client ID 正确也无法登录。

模板用 githubRepository、githubOwnerId、githubRepositoryId 构造该前缀，PR/main 共用。永久 ID 是公开标识，不是凭据。更换仓库后，可运行 `gh api repos/OWNER/REPO --jq '{repository: .full_name, ownerId: .owner.id, repositoryId: .id}'` 查询，并与 azure/login 日志中的 subject 核对。不添加通配符，也不改变现有角色权限。

修复启用顺序：设置 Entra 管理员标识后本机部署最新 Bicep，原位更新两条联合凭据；然后重跑失败的 PR 工作流。托管身份未更换，不需要因此修改 Client ID Variables。仅 push 或重跑无法更新 Azure 的信任。支持旧格式的其他仓库需按其真实 subject 调整，不能直接沿用本仓库的 ID。

参考：[GitHub immutable subject claims](https://docs.github.com/en/actions/reference/security/oidc)。

## InvalidResourceLocation 排查（T6.1o）

现有 ordkort-web 静态站点位于 eastus2，main.bicep 默认值和 main.bicepparam 的 staticWebAppLocation 必须保持该地区。若 GitHub 提示资源已在 eastus2、不能在 westeurope 创建，说明远程模板或参数与现有资源不一致。提交并推送正确配置后重跑 PR，无需删除站点、更换名称或重建数据库。修改其他资源的地区不能修复这个问题。

## 数据库无密码迁移（T6.1r）

这三阶段仅适用于现有部署。每次阶段切换都先 what-if 再 create，沿用上文命令，不改变名称、地区或数据库内容。**不要直接关闭密码认证。** 启用 Entra 可能触发服务器重启，安排短暂维护窗口。

### A. prepare：启用 Entra，保持现有网站连接

按第 2 节设置管理员标识和 prepare，然后部署。服务器同时接受 Entra 和旧密码，网站仍用旧 Key Vault 引用。模板不重设本地管理员密码。更新后先验证现有网站仍可使用。

查询输出（均不含秘密）：

```bash
az deployment group show --resource-group rg-ordkort --name ordkort-infrastructure --query properties.outputs --output json
```

记录 databaseHost、databaseIdentityObjectId。后者是网站运行身份的 Object ID，**不是** AZURE_CLIENT_ID 或 AZURE_PREVIEW_CLIENT_ID。

### B. 注册数据库角色并处理现有表

本机需已有 psql，且临时精确放行当前电脑公网 IP，或使用已允许的运维网络。Entra 不替代防火墙，不开放 0.0.0.0 或全网。完成 SQL 后删除临时电脑 IP 规则。

设置 PGHOST 为上述 databaseHost，APP_OBJECT_ID 为 databaseIdentityObjectId；两者是公开标识：

```bash
export PGHOST='<databaseHost>'
export PGSSLMODE=verify-full
export PGUSER="$ORDKORT_ENTRA_ADMIN_NAME"
APP_OBJECT_ID='<databaseIdentityObjectId>'
# 令牌只存当前进程环境，不输出、不写入文件；不要使用 set -x。
set +x
export PGPASSWORD=$(az account get-access-token --resource-type oss-rdbms --query accessToken --output tsv)
psql --dbname=postgres --set=identity_object_id="$APP_OBJECT_ID" --file=infra/sql/register-entra-principal.sql
```

注册脚本必须连接 postgres，用 Object ID 映射固定角色 ordkort_app，不授予 Entra 管理员权限。已存在角色会明确报错，先用 pgaadauth_list_principals(false) 核对映射，不删除或盲目替换。网站身份重建后也必须重新核对映射。

现有 EF 表属于原管理员。为保留启动迁移，需要将四张应用表（含迁移历史）转给 ordkort_app，Identity 序列随表转移。角色不是整个服务器管理员，但拥有应用表 DDL 权限，这是保留启动迁移的取舍。

现有部署必须先由 Entra 管理员执行 `GRANT ordkort_app TO ordkortadmin;`，让 prepare 阶段仍使用的原账号在表转移后保留权限；新建环境没有这个旧账号则跳过。再授权运维管理员可切换到该角色并运行：

```bash
psql --dbname=postgres --command='GRANT ordkort_app TO CURRENT_USER;'
psql --dbname=ordkort --file=infra/sql/grant-app-access.sql --set=ON_ERROR_STOP=on
unset PGPASSWORD
```

若现有表所有权阻止 Entra 管理员执行 ALTER，不要跳过错误或提前关闭密码登录。由 Entra 管理员先执行 `GRANT ordkort_app TO ordkortadmin;`，再由原表所有者 ordkortadmin 连接 ordkort 执行 grant-app-access.sql（迁移期间最后一次使用原密码，输入不回显；不要把密码写入脚本）。授权文件有事务、可重复执行，只转移已知应用表，不转移其他业务表或数据库所有权。新库无表时仅授予 CONNECT 和 public schema USAGE/CREATE；网站首次启动创建迁移表。

### C. managedIdentity：发布代码后切换网站

先将本任务的后端代码合并到 main 并通过 GitHub 发布成功，此时 prepare 仍兼容旧连接。再执行：

```bash
export ORDKORT_DB_AUTH_STAGE=managedIdentity
# 按第 3 节先 what-if，再 deployment group create
```

这一阶段 ConnectionStrings__Default 只含 Host/Port/Database/Username=ordkort_app/SSL Mode=VerifyFull，Database__Authentication=ManagedIdentity。网站只用自身托管身份获取 PostgreSQL 专用令牌，不回退到开发者 Azure CLI、GitHub 身份或密码。每次建立新物理连接时向同一个 Azure SDK 凭据实例请求有效令牌，SDK 负责缓存与刷新；取令牌失败时连接失败，不记录令牌。

检查 /api/decks、复习 POST 和网站重启后的启动迁移；/health 只能证明 HTTP 响应，不能证明数据库连接成功。核对数据数量及复习进度保留。确认新连接/重启正常后才进入最后阶段。

### D. entraOnly：关闭云端密码认证

```bash
export ORDKORT_DB_AUTH_STAGE=entraOnly
# 按第 3 节先 what-if，再 deployment group create
```

确认数据库 passwordAuth=Disabled、activeDirectoryAuth=Enabled，重启网站并再次验证查询/复习。之后每次部署都保持 entraOnly；参数文件默认也为 entraOnly，避免无意重新启用密码。关闭认证不等于擦除旧账号的历史密码或删除 Key Vault 秘密；旧秘密/旧读取角色清理由你确认成功后单独执行；旧管理员的 ordkort_app 成员授权也可在停止使用旧账号后单独撤销。

切换失败且密码尚未关闭时，可回到 prepare 恢复旧引用；原秘密、原读取授权必须仍在。关闭后若需回退，先由运维明确重新启用密码，不要让工作流自动回退。

### GitHub Variables 与本地测试

新增 Repository Variables：POSTGRES_ENTRA_ADMIN_OBJECT_ID、POSTGRES_ENTRA_ADMIN_NAME、DATABASE_AUTH_STAGE（与实际阶段一致，最终为 entraOnly）。PR what-if 只读取公开标识，无数据库密码/令牌。fork 仅用虚构标识编译；这些值不会配置到前端。现有部署/预览 OIDC 身份权限不扩大，不获得数据库数据访问。

本地 Compose/Testcontainers 继续使用 Password 模式，不要求 Azure 登录；仅 App Service Bicep 配置 ManagedIdentity。Azure.Identity 是唯一新增 NuGet 包。

验证边界：本地测试覆盖认证配置拒绝、专用 scope、令牌更新调用、取消传递，以及 PostgreSQL 角色的重复授权、迁移 DDL、序列写入与数据保留。真实托管身份、Entra 映射、授权传播和防火墙仍需按上述阶段在 Azure 验证。

官方参考：[Npgsql 令牌刷新](https://www.npgsql.org/doc/security)、[Azure 托管身份连接 PostgreSQL](https://learn.microsoft.com/azure/postgresql/security/security-connect-with-managed-identity)。

## ServerIsBusy 与防火墙部署（T6.1s）

同一 PostgreSQL 服务器可能拒绝并行管理写入。模板按服务器→Entra 管理员→数据库→防火墙更新，规则用 @batchSize(1) 逐条写入，避免内部并发。不更改现有白名单或资源名称。

若部署仍报 ServerIsBusy，停止同时运行的其他部署/Portal 更新，查询服务器状态并等到 Ready；失败部署可能已完成部分资源，不代表自动回滚。保持原迁移阶段（首次迁移应为 prepare），先 what-if 再重跑 create，无需删除资源或数据库。模块重复执行会更新同名规则，不会复制数据库。本地检查不能保证 Azure 不存在外部并发或服务端暂态错误。
