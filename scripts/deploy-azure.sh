#!/usr/bin/env bash
# 兼容 macOS 自带 Bash 3.2；在 zsh 中也请使用 bash scripts/deploy-azure.sh。
set +x
set -euo pipefail

usage() {
  cat <<'HELP'
Usage: bash scripts/deploy-azure.sh [--infra] [--help]

Default: build and publish code to the existing App Service.
--infra: preview and apply Bicep before publishing (requires the current database password).

Optional environment variables:
  AZURE_SUBSCRIPTION_ID  Target subscription; otherwise use the current Azure CLI subscription.
  AZURE_RESOURCE_GROUP   Existing resource group (default: rg-ordkort).
  AZURE_DEPLOYMENT_NAME  Bicep deployment name (default: ordkort-infrastructure).
  ORDKORT_DB_PASSWORD    Current database password; otherwise prompted in --infra mode.
HELP
}

update_infra=false
while [ "$#" -gt 0 ]; do
  case "$1" in
    --infra) update_infra=true ;;
    --help|-h) usage; exit 0 ;;
    *) printf 'Unknown option: %s\n' "$1" >&2; usage >&2; exit 2 ;;
  esac
  shift
done

# 从脚本位置定位仓库，避免调用者的当前目录影响构建和参数路径。
project_root=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
cd "$project_root"
resource_group=${AZURE_RESOURCE_GROUP:-rg-ordkort}
deployment_name=${AZURE_DEPLOYMENT_NAME:-ordkort-infrastructure}
deployment_temp=''
cleanup() {
  local status=$?
  if [ -n "$deployment_temp" ]; then rm -rf "$deployment_temp"; fi
  unset ORDKORT_DB_PASSWORD
  if [ "$status" -ne 0 ]; then
    printf 'Deployment stopped after an error; later steps were not executed.\n' >&2
  fi
}
trap cleanup EXIT

for tool in az node npm dotnet zip; do
  command -v "$tool" >/dev/null 2>&1 || { printf 'Missing command: %s\n' "$tool" >&2; exit 1; }
done

# 固定后续每条 Azure 命令的订阅，不修改用户的全局默认订阅。
subscription_id=${AZURE_SUBSCRIPTION_ID:-}
if [ -z "$subscription_id" ]; then
  subscription_id=$(az account show --query id --output tsv)
fi
[ -n "$subscription_id" ] || { printf 'Run az login and select a subscription first.\n' >&2; exit 1; }
region=$(az group show --subscription "$subscription_id" --name "$resource_group" --query location --output tsv)
printf 'Subscription: %s\nResource group: %s\nRegion: %s\n' "$subscription_id" "$resource_group" "$region"

if [ "$update_infra" = true ]; then
  # 更新基础设施要提供现有数据库密码，不要在这里随意输入新密码。
  if [ -z "${ORDKORT_DB_PASSWORD:-}" ]; then
    read -r -s -p 'Current PostgreSQL password: ' ORDKORT_DB_PASSWORD
    printf '\n'
  fi
  [ -n "$ORDKORT_DB_PASSWORD" ] || { printf 'Database password is empty.\n' >&2; exit 1; }
  export ORDKORT_DB_PASSWORD
  az bicep version >/dev/null
  az deployment group what-if --subscription "$subscription_id" \
    --resource-group "$resource_group" --parameters infra/main.bicepparam
  printf 'Apply the infrastructure changes above and publish code? Type yes: '
else
  printf 'Publish code to the existing application? Type yes: '
fi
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
  unset ORDKORT_DB_PASSWORD
fi

app_name=$(az deployment group show --subscription "$subscription_id" \
  --resource-group "$resource_group" --name "$deployment_name" \
  --query properties.outputs.appName.value --output tsv)
app_url=$(az deployment group show --subscription "$subscription_id" \
  --resource-group "$resource_group" --name "$deployment_name" \
  --query properties.outputs.appUrl.value --output tsv)
[ -n "$app_name" ] && [ -n "$app_url" ] || { printf 'Application outputs missing from the selected Bicep deployment.\n' >&2; exit 1; }

# 复用已经验证的整合发布脚本，失败时 set -e 阻止上传旧版本。
node scripts/publish-app.mjs
[ -f artifacts/publish/Ordkort.Api.dll ] || { printf 'Published DLL is missing.\n' >&2; exit 1; }
deployment_temp=$(mktemp -d "${TMPDIR:-/tmp}/ordkort-deploy.XXXXXX")
# 每次生成全新 ZIP，根目录直接包含 DLL，避免旧压缩包残留文件。
(cd artifacts/publish && zip -qr "$deployment_temp/ordkort.zip" .)
az webapp deploy --subscription "$subscription_id" \
  --resource-group "$resource_group" --name "$app_name" \
  --src-path "$deployment_temp/ordkort.zip" --type zip --output none
printf 'Deployment completed: %s\nVerify the page, /health and database-backed features.\n' "$app_url"
