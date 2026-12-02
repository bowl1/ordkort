-- 连接 ordkort，由现有表所有者或有权转移所有权的管理员执行。
-- 执行者必须有权 SET ROLE ordkort_app；身份映射先由 Entra 管理员完成。
BEGIN;
GRANT USAGE, CREATE ON SCHEMA public TO ordkort_app;
DO $$
DECLARE
    table_name text;
BEGIN
    EXECUTE format('GRANT CONNECT ON DATABASE %I TO ordkort_app', current_database());
    -- 只转移应用自己的四张表，不使用影响所有对象的 REASSIGN OWNED。
    FOREACH table_name IN ARRAY ARRAY['Decks', 'Cards', 'ReviewLogs', '__EFMigrationsHistory'] LOOP
        IF to_regclass(format('public.%I', table_name)) IS NOT NULL THEN
            EXECUTE format('ALTER TABLE public.%I OWNER TO ordkort_app', table_name);
        END IF;
    END LOOP;
END $$;
-- Identity 序列的所有权随所属表转移；后续迁移新建的对象由网站角色拥有。
COMMIT;
