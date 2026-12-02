-- 用 Entra 管理员连接 postgres 数据库执行；psql -v identity_object_id=<网站 principalId>。
-- Object ID 与 Client ID 不同；不通过显示名称猜测网站身份。
\set ON_ERROR_STOP on
SELECT * FROM pg_catalog.pgaadauth_create_principal_with_oid(
    'ordkort_app', :'identity_object_id', 'service', false, false);
-- 注册只执行一次；若角色已存在，应检查其映射，不能静默绑定到另一个身份。
SELECT * FROM pg_catalog.pgaadauth_list_principals(false);
