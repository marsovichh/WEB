-- Подготовка существующей базы к автоматическому назначению участка в Казани.
-- Миграция идемпотентна и не удаляет существующие записи.

BEGIN;

ALTER TABLE atms
    ADD COLUMN IF NOT EXISTS latitude DOUBLE PRECISION,
    ADD COLUMN IF NOT EXISTS longitude DOUBLE PRECISION,
    ADD COLUMN IF NOT EXISTS status VARCHAR(30) NOT NULL DEFAULT 'Operational',
    ADD COLUMN IF NOT EXISTS deleted_at TIMESTAMPTZ,
    ADD COLUMN IF NOT EXISTS out_of_service_since TIMESTAMPTZ,
    ADD COLUMN IF NOT EXISTS last_maintenance_date TIMESTAMPTZ,
    ADD COLUMN IF NOT EXISTS next_maintenance_date TIMESTAMPTZ,
    ADD COLUMN IF NOT EXISTS maintenance_interval_days INTEGER NOT NULL DEFAULT 30,
    ADD COLUMN IF NOT EXISTS estimated_repair_minutes INTEGER NOT NULL DEFAULT 90;

ALTER TABLE users
    ADD COLUMN IF NOT EXISTS created_at TIMESTAMPTZ NOT NULL DEFAULT NOW();

ALTER TABLE service_requests
    ADD COLUMN IF NOT EXISTS created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    ADD COLUMN IF NOT EXISTS completed_at TIMESTAMPTZ,
    ADD COLUMN IF NOT EXISTS due_date TIMESTAMPTZ,
    ADD COLUMN IF NOT EXISTS fault_type VARCHAR(120) NOT NULL DEFAULT 'Общая неисправность',
    ADD COLUMN IF NOT EXISTS repair_minutes INTEGER NOT NULL DEFAULT 60;

UPDATE atms SET status='Operational' WHERE status IS NULL OR BTRIM(status)='';
UPDATE atms SET maintenance_interval_days=30 WHERE maintenance_interval_days IS NULL OR maintenance_interval_days<1;
UPDATE atms SET estimated_repair_minutes=90 WHERE estimated_repair_minutes IS NULL OR estimated_repair_minutes<1;
ALTER TABLE atms ALTER COLUMN status SET DEFAULT 'Operational';
ALTER TABLE atms ALTER COLUMN status SET NOT NULL;
ALTER TABLE atms ALTER COLUMN maintenance_interval_days SET DEFAULT 30;
ALTER TABLE atms ALTER COLUMN maintenance_interval_days SET NOT NULL;
ALTER TABLE atms ALTER COLUMN estimated_repair_minutes SET DEFAULT 90;
ALTER TABLE atms ALTER COLUMN estimated_repair_minutes SET NOT NULL;

UPDATE users SET created_at=NOW() WHERE created_at IS NULL;
UPDATE service_requests SET created_at=NOW() WHERE created_at IS NULL;
UPDATE service_requests SET fault_type='Общая неисправность' WHERE fault_type IS NULL OR BTRIM(fault_type)='';
UPDATE service_requests SET repair_minutes=60 WHERE repair_minutes IS NULL OR repair_minutes<1;
ALTER TABLE users ALTER COLUMN created_at SET DEFAULT NOW();
ALTER TABLE users ALTER COLUMN created_at SET NOT NULL;
ALTER TABLE service_requests ALTER COLUMN created_at SET DEFAULT NOW();
ALTER TABLE service_requests ALTER COLUMN created_at SET NOT NULL;
ALTER TABLE service_requests ALTER COLUMN fault_type SET NOT NULL;
ALTER TABLE service_requests ALTER COLUMN repair_minutes SET NOT NULL;
ALTER TABLE service_requests ALTER COLUMN fault_type SET DEFAULT 'Общая неисправность';
ALTER TABLE service_requests ALTER COLUMN repair_minutes SET DEFAULT 60;

-- Универсальный участок используется, когда адрес уже геокодирован,
-- но точное административное деление в проекте не заведено.
INSERT INTO service_zones(name, city)
SELECT 'Общий участок Казани', 'Казань'
WHERE NOT EXISTS (
    SELECT 1 FROM service_zones
    WHERE name='Общий участок Казани' AND city='Казань'
);

UPDATE atms
SET zone_id = (
    SELECT id FROM service_zones
    WHERE name='Общий участок Казани' AND city='Казань'
    ORDER BY id LIMIT 1
)
WHERE zone_id IS NULL;

CREATE INDEX IF NOT EXISTS atms_location_idx ON atms(latitude, longitude);
CREATE INDEX IF NOT EXISTS requests_assignee_idx ON service_requests(assignee_user_id);
CREATE INDEX IF NOT EXISTS requests_created_at_idx ON service_requests(created_at DESC);
CREATE INDEX IF NOT EXISTS requests_due_date_idx ON service_requests(due_date);

COMMIT;
