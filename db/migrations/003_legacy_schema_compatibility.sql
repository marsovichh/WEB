-- Совместимость существующей БД с текущей версией ATM Service.
-- Скрипт идемпотентный: повторный запуск не удаляет и не пересоздаёт данные.
-- Выполнять в базе course_atm через pgAdmin / Query Tool.

BEGIN;

-- Поле используется UsersController при выводе списка пользователей.
ALTER TABLE users
    ADD COLUMN IF NOT EXISTS created_at TIMESTAMPTZ NOT NULL DEFAULT NOW();

-- Техническое состояние и служебные поля, используемые AtmsController.
ALTER TABLE atms
    ADD COLUMN IF NOT EXISTS latitude DOUBLE PRECISION,
    ADD COLUMN IF NOT EXISTS longitude DOUBLE PRECISION,
    ADD COLUMN IF NOT EXISTS status VARCHAR(30) NOT NULL DEFAULT 'Operational',
    ADD COLUMN IF NOT EXISTS deleted_at TIMESTAMPTZ,
    ADD COLUMN IF NOT EXISTS out_of_service_since TIMESTAMPTZ,
    ADD COLUMN IF NOT EXISTS last_maintenance_date TIMESTAMPTZ,
    ADD COLUMN IF NOT EXISTS next_maintenance_date TIMESTAMPTZ,
    ADD COLUMN IF NOT EXISTS maintenance_interval_days INT NOT NULL DEFAULT 30,
    ADD COLUMN IF NOT EXISTS estimated_repair_minutes INT NOT NULL DEFAULT 90;

-- Для старых строк, если столбцы существовали, но допускали NULL.
UPDATE atms
SET status = 'Operational'
WHERE status IS NULL OR BTRIM(status) = '';

UPDATE atms
SET maintenance_interval_days = 30
WHERE maintenance_interval_days IS NULL OR maintenance_interval_days < 1;

UPDATE atms
SET estimated_repair_minutes = 90
WHERE estimated_repair_minutes IS NULL OR estimated_repair_minutes < 1;

ALTER TABLE atms ALTER COLUMN status SET DEFAULT 'Operational';
ALTER TABLE atms ALTER COLUMN status SET NOT NULL;
ALTER TABLE atms ALTER COLUMN maintenance_interval_days SET DEFAULT 30;
ALTER TABLE atms ALTER COLUMN maintenance_interval_days SET NOT NULL;
ALTER TABLE atms ALTER COLUMN estimated_repair_minutes SET DEFAULT 90;
ALTER TABLE atms ALTER COLUMN estimated_repair_minutes SET NOT NULL;

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1
        FROM pg_constraint
        WHERE conname = 'atms_status_check'
          AND conrelid = 'atms'::regclass
    ) THEN
        ALTER TABLE atms
            ADD CONSTRAINT atms_status_check
            CHECK (status IN ('Operational', 'NeedsMaintenance', 'UnderRepair', 'OutOfService'));
    END IF;
END $$;

CREATE INDEX IF NOT EXISTS atms_location_idx ON atms(latitude, longitude);
CREATE INDEX IF NOT EXISTS atms_deleted_idx ON atms(deleted_at);
CREATE INDEX IF NOT EXISTS atms_next_maintenance_idx
    ON atms(next_maintenance_date)
    WHERE deleted_at IS NULL;

COMMIT;
