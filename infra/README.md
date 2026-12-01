# Azure App Service 部署

本模板为 Ordkort 创建 Linux App Service、Azure Database for PostgreSQL Flexible Server 和 Azure Key Vault。前后端使用同一个网站，部署包来自 `artifacts/publish/`。

## 文件和资源

| 文件 | 作用 |
| --- | --- |
| `main.bicep` | App Service Plan、.NET 10 网站、PostgreSQL 17、ordkort 数据库、Key Vault、托管身份和只读授权 |
| `main.bicepparam` | 名称、规格等参数；从环境变量读取数据库密码 |
| `postgres-firewall.bicep` | 根据网站的可能出口 IP，为数据库逐个创建防火墙规则 |

`param` 是部署时输入，`resource` 声明需要的 Azure 资源，`output` 返回非敏感部署结果。`module` 把防火墙规则拆成一个子部署：网站建好后才知道出口 IP，子部署收到这些地址后才能确定规则数量。

默认配置是 App Service F1（Free，共享计算资源）、PostgreSQL Standard_B1ms、32 GiB 存储和 7 天备份，无高可用。模板只允许网站选择 F1，关闭 Always On，并省略专用实例数量配置。健康检查路径 /health 继续保留，但 F1 不支持扩展实例来实现故障切换。

F1 每天有 60 分钟 CPU 用量额度，不是网站只能访问一小时；空闲后可能卸载，再次访问会有冷启动。它适合学习和演示，不承诺全天候可用。见 [Linux App Service 价格及配额](https://azure.microsoft.com/pricing/details/app-service/linux/)。

网站 F1 免费不代表整个方案免费：PostgreSQL 的计算、存储和备份是否免费取决于订阅资格及剩余额度；Key Vault 操作单独核对计费。部署前检查 [PostgreSQL 价格](https://azure.microsoft.com/pricing/details/postgresql/flexible-server/)，以及自己的免费服务使用情况。地区、规格和订阅配额是否可用仍需云端验证；模板不会自动降级或改用付费规格。

## 1. 本地检查

需要 Azure CLI、Bicep CLI、Node.js。当前开发机的 Bicep 装在临时配置目录，因此本机验证使用：

```bash
AZURE_CONFIG_DIR=/tmp/ordkort-azure-cli node scripts/check-infra.mjs
```

其他环境可使用正常的 Azure CLI 配置：

```bash
az bicep install
node scripts/check-infra.mjs
```

检查会编译模板和示例参数，验证运行时、HTTPS、数据库、安全密码参数、TLS 连接、防火墙规则，以及 Key Vault 引用、托管身份和只读 RBAC 授权；不登录 Azure、不创建资源。编译结果只保存在临时目录，验证结束后删除。参数编译使用明确的虚构测试值。

不要将带真实密码的 `.bicepparam` 编译结果保存或提交到仓库；实际部署让 CLI 直接读取参数文件。

## 2. 准备订阅和密码

以下为 **Bash** 命令，在仓库根目录执行；终端使用 zsh 时可先执行 `bash`。

```bash
az login
az account set --subscription '<你的订阅名称或 ID>'

# 输入时不回显；不要把密码直接写在命令行或参数文件中。
read -r -s -p 'PostgreSQL password: ' ORDKORT_DB_PASSWORD
printf '\n'
export ORDKORT_DB_PASSWORD
```

密码须为 12–128 个字符，符合 Azure PostgreSQL 密码要求（大小写字母、数字、特殊字符中至少三类），并妥善保存以供以后重复部署使用。`@secure()` 保护部署参数；实际连接字符串存入 Key Vault 的 `database-connection` 秘密，App Service 的 `ConnectionStrings__Default` 只保存引用，不从模板输出密码或连接字符串。

部署账号除了资源创建和秘密写入权限，还必须有 `Microsoft.Authorization/roleAssignments/write`，以便为网站身份授予读取权限。Owner 通常具备所需角色分配能力，单独的 Contributor 不具备。模板不自动给部署者授予读取秘密的权限。

可在 `main.bicepparam` 修改非敏感参数；网站规格限定为 F1，数据库规格独立选择。`namePrefix` 使用 3–12 个小写字母或数字，以字母开头；模板根据资源组 ID 添加稳定后缀。

## 3. 预览，然后创建基础设施

以下命令会操作 Azure：`group create` 创建资源组；`what-if` 预览变化；`deployment group create` 真正创建或更新付费资源。本文只提供命令，当前任务没有执行它们。

```bash
az group create --name rg-ordkort --location northeurope

az deployment group what-if \
  --resource-group rg-ordkort \
  --parameters infra/main.bicepparam

az deployment group create \
  --name ordkort-infrastructure \
  --resource-group rg-ordkort \
  --parameters infra/main.bicepparam

unset ORDKORT_DB_PASSWORD
```

参数文件中的 `using` 已关联模板，不需要再传 `--template-file`。地区默认与资源组一致。不要为实际账号随意更改资源组名称或名称前缀：它们影响生成的资源名称，可能创建另一套资源。

数据库有公网端点，但防火墙只放行 App Service 的可能出口 IP，不使用“允许所有 Azure 服务”的 0.0.0.0 规则，也不开放所有互联网地址。出口 IP 可能被其他应用共享，因此这不是应用身份验证；数据库仍要求密码及 TLS。当前电脑不能直接连接云端数据库，需要诊断时再明确添加自己的 IP。

更换 App Service Plan、重建网站等操作可能改变出口 IP，需要重新部署规则并核对数据库防火墙，删除过时规则。增量部署不会自动清理不再声明的旧规则。

## 4. 上传应用

Bicep 创建基础设施，应用 ZIP 通过 CLI 单独发布。基础设施创建后网站尚无业务代码，此时健康检查可能暂时失败。先完成本地打包：

```bash
node scripts/publish-app.mjs
```

将发布目录的**内容**打包，ZIP 根目录直接包含 Ordkort.Api.dll 和 wwwroot：

```bash
(cd artifacts/publish && zip -qr ../ordkort.zip .)

app_name=$(az deployment group show \
  --resource-group rg-ordkort \
  --name ordkort-infrastructure \
  --query properties.outputs.appName.value --output tsv)

az webapp deploy \
  --resource-group rg-ordkort \
  --name "$app_name" \
  --src-path artifacts/ordkort.zip \
  --type zip

az deployment group show \
  --resource-group rg-ordkort \
  --name ordkort-infrastructure \
  --query properties.outputs.appUrl.value --output tsv
```

打开输出的 HTTPS 网站，验证卡组和复习流程。首次运行沿用应用已有的迁移和词表导入；本地学习进度不会自动迁移到云端。当前应用没有用户账号，所有访问者共享同一份复习进度。

网站通过 `ConnectionStrings__Default` 的 Key Vault 引用获取实际连接字符串，使用 `SSL Mode=VerifyFull` 验证证书和主机名；运行环境为 Production，不开放开发 CORS 或 Scalar。后续只改业务代码时，重新打包和上传即可。

## Key Vault 工作方式与排查

```text
终端密码 → 安全部署参数 → PostgreSQL 账号 + Key Vault 中的完整连接字符串
                                               ↑ 只读 RBAC 授权
浏览器 → App Service（系统分配托管身份）→ 平台解析秘密引用 → .NET 配置
```

App Service 应用设置保存 `@Microsoft.KeyVault(SecretUri=...)`，平台使用网站的系统分配托管身份读取秘密，再将解析结果提供给程序。C# 仍调用 `GetConnectionString("Default")`，不添加 NuGet 包。网站只拥有这个保管库范围内的 `Key Vault Secrets User` 角色，不能写秘密或管理保管库。

Key Vault 使用公开 HTTPS 端点和 RBAC 认证，不套用 PostgreSQL 的出口 IP 白名单。官方说明秘密引用请求的来源地址可能与网站出口地址不同。公开端点不代表匿名用户能读取秘密；此方案没有配置私有网络。

首次部署时角色授权传播可能有延迟。资源部署成功后，到 App Service → Environment variables / Configuration 查看连接设置的 Key Vault 引用状态，确认解析成功再验证网站。如果启动失败，优先检查网站身份、角色授权和秘密状态；不要把秘密内容或完整连接字符串贴进日志。

需要强制重新解析引用时，在前文已经设置 `app_name` 的 Bash 终端运行：

```bash
app_id=$(az webapp show --resource-group rg-ordkort --name "$app_name" --query id --output tsv)
az rest --method post \
  --uri "https://management.azure.com${app_id}/config/configreferences/appsettings/refresh?api-version=2022-03-01" \
  --output none
az webapp restart --resource-group rg-ordkort --name "$app_name"
```

引用不固定秘密版本，平台可刷新到最新版本，正常缓存刷新可能需要最多 24 小时。更新 Key Vault 秘密不会自动修改 PostgreSQL 密码；密码轮换必须同步更新数据库与秘密。重复部署仍需提供正确的数据库密码，并会重新写入连接秘密，不能把模板部署当作自动密码轮换。

保管库启用了软删除、7 天保留和清除保护。误删后应恢复原保管库；在保留期内不能通过永久清除来立即复用同名资源。不要将删除并重建资源组作为普通更新方式。网站被删除重建后托管身份会变化；应清理旧的角色分配，再为新身份部署授权，避免同名角色分配无法更换 principalId。

Key Vault 的 Standard 秘密操作有独立计费规则；不能仅凭 F1 或 PostgreSQL 免费额度认定整个方案免费，见 [Key Vault 价格](https://azure.microsoft.com/pricing/details/key-vault/)。

## 验证边界

本地编译和契约检查无法证明订阅配额、地区容量、实际网络连通性和网站启动均成功。云端 `what-if`、资源创建、上传、首次初始化及浏览器验证需在真正部署时完成。模板不包含自动发布流水线或用户账号系统。

## 使用自动化脚本更新现有部署

已部署完成后，日常发布代码可以在仓库根目录执行：

```bash
bash scripts/deploy-azure.sh
```

脚本显示订阅、资源组和地区，输入 `yes` 后自动构建前后端、生成临时 ZIP 并上传，最后输出网站地址。默认不更新 Bicep，不要求数据库密码，不修改 Key Vault 秘密。网站输出从原来的 `ordkort-infrastructure` 部署记录读取，需要保留该部署记录。

需要同时更新基础设施时执行：

```bash
bash scripts/deploy-azure.sh --infra
```

该模式读取现有数据库密码、先运行 what-if，输入 `yes` 后才应用 Bicep 并上传代码。它复用已有资源组，不自动创建另一套资源，也不能绕过订阅配额；部署账号仍需前文说明的权限。Azure CLI 须先登录、Bicep 编译器须已安装。

可以在调用前设置 `AZURE_SUBSCRIPTION_ID`、`AZURE_RESOURCE_GROUP` 和 `AZURE_DEPLOYMENT_NAME` 选择目标；默认使用当前 CLI 订阅、`rg-ordkort` 和 `ordkort-infrastructure`。后续所有 Azure 命令显式绑定同一订阅，不修改 CLI 全局选择。不要把密码直接写在命令参数里。

脚本兼容 macOS Bash 3.2，失败立即停止，并清理临时 ZIP；无需修改 zsh 默认设置。成功上传后仍要检查网站和业务 API 是否正常。

本地验证（不访问 Azure，全部云命令使用模拟程序）：

```bash
bash -n scripts/deploy-azure.sh
node scripts/check-deploy-script.mjs
```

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
