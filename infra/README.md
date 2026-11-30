# Azure App Service 部署

本模板为 Ordkort 创建 Linux App Service 和 Azure Database for PostgreSQL Flexible Server。前后端使用同一个网站，部署包来自 `artifacts/publish/`。

## 文件和资源

| 文件 | 作用 |
| --- | --- |
| `main.bicep` | App Service Plan、.NET 10 网站、PostgreSQL 17、ordkort 数据库和应用设置 |
| `main.bicepparam` | 名称、规格等参数；从环境变量读取数据库密码 |
| `postgres-firewall.bicep` | 根据网站的可能出口 IP，为数据库逐个创建防火墙规则 |

`param` 是部署时输入，`resource` 声明需要的 Azure 资源，`output` 返回非敏感部署结果。`module` 把防火墙规则拆成一个子部署：网站建好后才知道出口 IP，子部署收到这些地址后才能确定规则数量。

默认配置是单实例 App Service B1、PostgreSQL Standard_B1ms、32 GiB 存储和 7 天备份，无高可用。App Service 与数据库均可能收费，部署前在订阅所在地区核对 [App Service 价格](https://azure.microsoft.com/pricing/details/app-service/linux/) 和 [PostgreSQL 价格](https://azure.microsoft.com/pricing/details/postgresql/flexible-server/)。规格、地区和配额是否可用需要在自己的订阅中确认。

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

检查会编译模板和示例参数，验证运行时、HTTPS、数据库、安全密码参数、TLS 连接和防火墙规则；不登录 Azure、不创建资源。编译结果只保存在临时目录，验证结束后删除。参数编译使用明确的虚构测试值。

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

密码须为 12–128 个字符，符合 Azure PostgreSQL 密码要求（大小写字母、数字、特殊字符中至少三类），并妥善保存以供以后重复部署使用。`@secure()` 保护部署参数；网站连接字符串存于 App Service 应用设置，不从模板输出。

修改 `main.bicepparam` 的非敏感参数即可选择规格。`namePrefix` 使用 3–12 个小写字母或数字，以字母开头；模板根据资源组 ID 添加稳定后缀。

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

网站通过 `ConnectionStrings__Default` 连接数据库，使用 `SSL Mode=VerifyFull` 验证证书和主机名；运行环境为 Production，不开放开发 CORS 或 Scalar。后续只改业务代码时，重新打包和上传即可。

## 验证边界

本地编译和契约检查无法证明订阅配额、地区容量、实际网络连通性和网站启动均成功。云端 `what-if`、资源创建、上传、首次初始化及浏览器验证需在真正部署时完成。模板不包含自动发布流水线、账号系统或 Key Vault。

## 官方参考

- [Bicep 参数文件](https://learn.microsoft.com/azure/azure-resource-manager/bicep/parameter-files)
- [App Service .NET 10 部署](https://learn.microsoft.com/azure/app-service/quickstart-dotnetcore)
- [App Service 出口 IP](https://learn.microsoft.com/azure/app-service/overview-inbound-outbound-ips)
- [PostgreSQL 资源属性](https://learn.microsoft.com/azure/templates/microsoft.dbforpostgresql/2024-08-01/flexibleservers)
- [App Service ZIP 发布](https://learn.microsoft.com/azure/app-service/deploy-zip)
