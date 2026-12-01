#!/usr/bin/env bash
# 兼容 macOS 自带 Bash 3.2；在 zsh 中也请使用 bash scripts/deploy-azure.sh。
# 关闭逐条命令回显，避免敏感变量展开后被打印到终端。
set +x
# -e：普通命令失败就退出；-u：读取未定义变量时报错。
# pipefail：管道中任何命令失败，整条管道都算失败；条件判断中的失败按判断逻辑处理。
set -euo pipefail

# 定义帮助函数；带引号的 HELP 分隔符让帮助文本按原样输出，不展开变量。
usage() {
  cat <<'HELP'
Usage: bash scripts/deploy-azure.sh [--infra] [--help]

Default: build and publish the API to the existing App Service.
Frontend: deployed separately from GitHub Actions to Static Web Apps.
--infra: preview and apply Bicep before publishing (requires the current database password).

Optional environment variables:
  AZURE_SUBSCRIPTION_ID  Target subscription; otherwise use the current Azure CLI subscription.
  AZURE_RESOURCE_GROUP   Existing resource group (default: rg-ordkort).
  AZURE_DEPLOYMENT_NAME  Bicep deployment name (default: ordkort-infrastructure).
  ORDKORT_DB_PASSWORD    Current database password; otherwise prompted in --infra mode.
HELP
}

# 默认只更新应用代码，避免每次发布都重新写入数据库密码和 Key Vault 秘密。
update_infra=false
# $# 是剩余参数个数，$1 是当前参数；case 分别处理各选项。
while [ "$#" -gt 0 ]; do
  case "$1" in
    --infra) update_infra=true ;;
    --help|-h) usage; exit 0 ;;
    *) printf 'Unknown option: %s\n' "$1" >&2; usage >&2; exit 2 ;;
  esac
  # 丢弃已处理的第一个参数，让下一个参数变为 $1。
  shift
done

# 从脚本位置定位仓库，避免调用者的当前目录影响构建和参数路径。
# $(...) 获取命令输出；BASH_SOURCE[0] 是当前脚本路径，dirname 取所在目录。
project_root=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
cd "$project_root"
# ${变量:-默认值} 在变量未设置或为空时使用默认值，兼容 set -u。
resource_group=${AZURE_RESOURCE_GROUP:-rg-ordkort}
deployment_name=${AZURE_DEPLOYMENT_NAME:-ordkort-infrastructure}
deployment_temp=''
# 无论成功、取消还是失败，退出时都清理本次临时文件与脚本进程中的密码。
cleanup() {
  # $? 保存上一条命令的退出码：0 表示成功，非 0 表示失败；必须先保存。
  local status=$?
  # -n 判断字符串非空；路径来自本脚本的 mktemp，不删除仓库发布目录。
  if [ -n "$deployment_temp" ]; then rm -rf "$deployment_temp"; fi
  # 只清除脚本及后续子进程中的变量，不会修改启动它的父终端环境。
  unset ORDKORT_DB_PASSWORD
  if [ "$status" -ne 0 ]; then
    printf 'Deployment stopped after an error; later steps were not executed.\n' >&2
  fi
}
# 注册退出钩子，正常 exit 和错误退出都会执行 cleanup；不代表回滚 Azure 资源。
trap cleanup EXIT

# 提前确认依赖可用；command -v 只查找命令，不执行工具或安装软件。
for tool in az node npm dotnet zip; do
  # >/dev/null 2>&1 丢弃标准输出与错误输出；|| 后的块只在查找失败时执行。
  command -v "$tool" >/dev/null 2>&1 || { printf 'Missing command: %s\n' "$tool" >&2; exit 1; }
done

# 固定后续每条 Azure 命令的订阅，不修改用户的全局默认订阅。
subscription_id=${AZURE_SUBSCRIPTION_ID:-}
if [ -z "$subscription_id" ]; then
  # --query 提取订阅 ID，--output tsv 输出纯文本，便于赋值给 Shell 变量。
  subscription_id=$(az account show --query id --output tsv)
fi
[ -n "$subscription_id" ] || { printf 'Run az login and select a subscription first.\n' >&2; exit 1; }
# 这里只读取已有资源组，资源组不存在或账号无权访问时就停止。
region=$(az group show --subscription "$subscription_id" --name "$resource_group" --query location --output tsv)
printf 'Subscription: %s\nResource group: %s\nRegion: %s\n' "$subscription_id" "$resource_group" "$region"

if [ "$update_infra" = true ]; then
  # 更新基础设施要提供现有数据库密码，不要在这里随意输入新密码。
  if [ -z "${ORDKORT_DB_PASSWORD:-}" ]; then
    # Bash read：-r 不解释反斜杠，-s 隐藏输入，-p 显示提示。
    read -r -s -p 'Current PostgreSQL password: ' ORDKORT_DB_PASSWORD
    printf '\n'
  fi
  [ -n "$ORDKORT_DB_PASSWORD" ] || { printf 'Database password is empty.\n' >&2; exit 1; }
  # export 让 Azure CLI 子进程读取此变量，供 .bicepparam 的 readEnvironmentVariable 使用。
  export ORDKORT_DB_PASSWORD
  # 检查 Bicep 已安装；不自动安装，以免改变本机工具配置。
  az bicep version >/dev/null
  # what-if 预览差异，不应用模板；末尾的反斜杠表示下一行仍属于同一命令。
  az deployment group what-if --subscription "$subscription_id" \
    --resource-group "$resource_group" --parameters infra/main.bicepparam
  printf 'Apply the infrastructure changes above and publish code? Type yes: '
else
  printf 'Publish code to the existing application? Type yes: '
fi
# 必须准确输入 yes 才继续；空输入或其他内容均按取消处理。
read -r confirmation
if [ "$confirmation" != yes ]; then
  printf 'Cancelled.\n'
  exit 0
fi

if [ "$update_infra" = true ]; then
  # --output none 不打印部署结果；密码只通过环境变量进入安全参数。
  az deployment group create --subscription "$subscription_id" \
    --name "$deployment_name" --resource-group "$resource_group" \
    --parameters infra/main.bicepparam --output none
  # 只清除脚本及后续子进程中的变量，不会修改启动它的父终端环境。
  unset ORDKORT_DB_PASSWORD
fi

# 查询原 Bicep 部署的 outputs，获取实际网站名与地址，不自己猜测生成的名称。
app_name=$(az deployment group show --subscription "$subscription_id" \
  --resource-group "$resource_group" --name "$deployment_name" \
  --query properties.outputs.appName.value --output tsv)
app_url=$(az deployment group show --subscription "$subscription_id" \
  --resource-group "$resource_group" --name "$deployment_name" \
  --query properties.outputs.appUrl.value --output tsv)
# && 表示前一条件成功才检查下一条件；缺少任何输出都不能继续上传。
[ -n "$app_name" ] && [ -n "$app_url" ] || { printf 'Application outputs missing from the selected Bicep deployment.\n' >&2; exit 1; }

# 前端由 GitHub 发布到 Static Web Apps；这里只打包后端，失败时不上传旧版本。
node scripts/publish-app.mjs --api-only
# -f 检查文件存在，防止缺少后端入口时误上传不完整发布包。
[ -f artifacts/publish/Ordkort.Api.dll ] || { printf 'Published DLL is missing.\n' >&2; exit 1; }
# mktemp 创建独立临时目录，避免并行发布或旧 ZIP 互相干扰。
deployment_temp=$(mktemp -d "${TMPDIR:-/tmp}/ordkort-deploy.XXXXXX")
# 每次生成全新 ZIP，根目录直接包含 DLL，避免旧压缩包残留文件。
# (...) 在子 Shell 中切目录，结束后主脚本仍位于仓库根目录；. 表示目录内容。
(cd artifacts/publish && zip -qr "$deployment_temp/ordkort.zip" .)
# 上传现成 ZIP，并清理旧部署文件，移除之前整合部署留下的前端。
# 数据库存储独立于应用目录；这一步不删除数据库或 Key Vault。
az webapp deploy --subscription "$subscription_id" \
  --resource-group "$resource_group" --name "$app_name" \
  --src-path "$deployment_temp/ordkort.zip" --type zip --clean true --output none
# 上传成功仍不等于业务验证成功，因此提醒检查页面、健康检查和数据库功能。
printf 'Deployment completed: %s\nVerify /health and database-backed APIs. Frontend deploys separately through GitHub Actions.\n' "$app_url"
