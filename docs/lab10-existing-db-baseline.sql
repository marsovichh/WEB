-- EF Core baseline для УЖЕ СОЗДАННОЙ базы course_atm.
-- Скрипт НЕ создаёт и НЕ изменяет прикладные таблицы и данные.
-- Перед запуском сделайте резервную копию БД и убедитесь, что её схема
-- соответствует текущему проекту (db/schema.sql и AtmDbContext).
-- НЕ выполнять на пустой БД: для неё используйте dotnet ef database update.

BEGIN;

DO $$
DECLARE
    required_tables text[] := ARRAY[
        'users', 'service_zones', 'atms',
        'request_types', 'fault_types', 'service_requests'
    ];
    missing_table text;
BEGIN
    FOREACH missing_table IN ARRAY required_tables LOOP
        IF to_regclass('public.' || missing_table) IS NULL THEN
            RAISE EXCEPTION 'Baseline остановлен: отсутствует таблица public.%', missing_table;
        END IF;
    END LOOP;

    IF NOT EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema='public' AND table_name='service_requests' AND column_name='fault_type_id'
    ) THEN
        RAISE EXCEPTION 'Baseline остановлен: отсутствует service_requests.fault_type_id';
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM information_schema.columns
        WHERE table_schema='public' AND table_name='atms' AND column_name='deleted_at'
    ) THEN
        RAISE EXCEPTION 'Baseline остановлен: отсутствует atms.deleted_at';
    END IF;
END $$;

CREATE TABLE IF NOT EXISTS public."__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL,
    CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId")
);

INSERT INTO public."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261205221220_InitialCreate', '8.0.11')
ON CONFLICT ("MigrationId") DO NOTHING;

COMMIT;

-- После выполнения из каталога backend:
-- dotnet ef migrations list
-- InitialCreate должна отображаться как применённая.
