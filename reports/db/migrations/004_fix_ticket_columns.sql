-- Совместимость старой базы с текущим TicketService.
-- Выполнять в БД course_atm через pgAdmin / Query Tool.
-- Скрипт идемпотентный: повторный запуск безопасен, существующие заявки сохраняются.

BEGIN;

ALTER TABLE service_requests
    ADD COLUMN IF NOT EXISTS created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    ADD COLUMN IF NOT EXISTS completed_at TIMESTAMPTZ,
    ADD COLUMN IF NOT EXISTS due_date TIMESTAMPTZ,
    ADD COLUMN IF NOT EXISTS fault_type VARCHAR(120) NOT NULL DEFAULT 'Общая неисправность',
    ADD COLUMN IF NOT EXISTS repair_minutes INTEGER NOT NULL DEFAULT 60;

UPDATE service_requests
SET fault_type = 'Общая неисправность'
WHERE fault_type IS NULL OR BTRIM(fault_type) = '';

UPDATE service_requests
SET repair_minutes = 60
WHERE repair_minutes IS NULL OR repair_minutes < 1;

ALTER TABLE service_requests
    ALTER COLUMN created_at SET DEFAULT NOW(),
    ALTER COLUMN created_at SET NOT NULL,
    ALTER COLUMN fault_type SET DEFAULT 'Общая неисправность',
    ALTER COLUMN fault_type SET NOT NULL,
    ALTER COLUMN repair_minutes SET DEFAULT 60,
    ALTER COLUMN repair_minutes SET NOT NULL;

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint
        WHERE conname = 'service_requests_repair_minutes_check'
          AND conrelid = 'service_requests'::regclass
    ) THEN
        ALTER TABLE service_requests
            ADD CONSTRAINT service_requests_repair_minutes_check CHECK (repair_minutes > 0);
    END IF;
END $$;

CREATE INDEX IF NOT EXISTS requests_fault_type_idx ON service_requests(fault_type);
CREATE INDEX IF NOT EXISTS requests_repair_minutes_idx ON service_requests(repair_minutes);

COMMIT;
