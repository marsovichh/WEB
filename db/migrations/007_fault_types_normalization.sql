-- 007: Normalize fault catalog and align supporting constraints.
-- Safe for existing installations: copies legacy fault_type values before removing the text column.
BEGIN;

-- Legacy CashCollection was removed from the product; preserve requests as Repair.
UPDATE service_requests SET type_id=2 WHERE type_id=3;

CREATE TABLE IF NOT EXISTS fault_types (
    id SERIAL PRIMARY KEY,
    code VARCHAR(40) NOT NULL UNIQUE,
    name VARCHAR(120) NOT NULL UNIQUE,
    request_type_id SMALLINT NOT NULL REFERENCES request_types(id),
    standard_repair_minutes INTEGER NOT NULL CHECK (standard_repair_minutes > 0),
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- Seed canonical fault catalog. Names are kept stable because existing requests
-- refer to them through the legacy text column during migration.
INSERT INTO fault_types(code, name, request_type_id, standard_repair_minutes)
VALUES
 ('SOFTWARE_FAILURE','Сбой программного обеспечения',2,30),
 ('PROCESSING_CONNECTION','Проблема связи с процессинговым центром',2,40),
 ('DISPLAY_KEYBOARD','Неисправность дисплея или клавиатуры',2,45),
 ('CARD_READER','Неисправность картридера',2,60),
 ('POWER_FAILURE','Сбой электропитания',2,60),
 ('CASH_DISPENSER','Неисправность диспенсера',2,120),
 ('CASH_JAM','Замятие банкнот',2,45),
 ('SCHEDULED_MAINTENANCE','Плановое техническое обслуживание',1,90)
ON CONFLICT (code) DO UPDATE
SET name=EXCLUDED.name,
    request_type_id=EXCLUDED.request_type_id,
    standard_repair_minutes=EXCLUDED.standard_repair_minutes,
    is_active=TRUE;

-- Preserve previously used custom/legacy fault labels as active catalog entries.
INSERT INTO fault_types(code, name, request_type_id, standard_repair_minutes)
SELECT
    'LEGACY_' || UPPER(SUBSTRING(MD5(BTRIM(sr.fault_type)) FROM 1 FOR 16)),
    LEFT(BTRIM(sr.fault_type),120),
    COALESCE(MIN(sr.type_id),2),
    GREATEST(COALESCE(MAX(sr.repair_minutes),60),1)
FROM service_requests sr
WHERE sr.fault_type IS NOT NULL
  AND BTRIM(sr.fault_type) <> ''
  AND NOT EXISTS (
      SELECT 1 FROM fault_types ft WHERE ft.name=BTRIM(sr.fault_type)
  )
GROUP BY BTRIM(sr.fault_type)
ON CONFLICT (code) DO NOTHING;

ALTER TABLE service_requests
    ADD COLUMN IF NOT EXISTS fault_type_id INTEGER;

UPDATE service_requests sr
SET fault_type_id=ft.id
FROM fault_types ft
WHERE sr.fault_type_id IS NULL
  AND ft.name=BTRIM(sr.fault_type);

-- Fallback for blank/null historical values.
INSERT INTO fault_types(code,name,request_type_id,standard_repair_minutes)
VALUES ('LEGACY_GENERAL','Общая неисправность',2,60)
ON CONFLICT (code) DO NOTHING;

UPDATE service_requests
SET fault_type_id=(SELECT id FROM fault_types WHERE code='LEGACY_GENERAL')
WHERE fault_type_id IS NULL;

ALTER TABLE service_requests
    ALTER COLUMN fault_type_id SET NOT NULL;

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint
        WHERE conname='fk_service_requests_fault_type'
          AND conrelid='service_requests'::regclass
    ) THEN
        ALTER TABLE service_requests
            ADD CONSTRAINT fk_service_requests_fault_type
            FOREIGN KEY (fault_type_id) REFERENCES fault_types(id);
    END IF;
END $$;

-- Historical repair_minutes is intentionally retained as a snapshot:
-- changing a catalog norm must not rewrite a previously issued due date.
ALTER TABLE service_requests DROP COLUMN IF EXISTS fault_type;

-- Remove the per-ATM repair estimate from the active model; repair duration
-- now belongs to the fault catalog. Keep maintenance interval per ATM.
ALTER TABLE atms DROP COLUMN IF EXISTS estimated_repair_minutes;

-- Uniqueness for service zones; duplicate rows are deliberately not auto-merged
-- because their ATM references must be reviewed before consolidation.
DO $$
BEGIN
    IF EXISTS (
        SELECT 1 FROM service_zones
        GROUP BY city, name HAVING COUNT(*) > 1
    ) THEN
        RAISE NOTICE 'Duplicate service_zones(city,name) exist; unique index was not created. Review duplicates manually.';
    ELSE
        CREATE UNIQUE INDEX IF NOT EXISTS ux_service_zones_city_name
            ON service_zones(city,name);
    END IF;
END $$;

-- Useful indexes for actual filtering and joins.
CREATE INDEX IF NOT EXISTS ix_service_requests_fault_type_id
    ON service_requests(fault_type_id);
CREATE INDEX IF NOT EXISTS ix_service_requests_assignee_status_created
    ON service_requests(assignee_user_id,status,created_at DESC);
CREATE INDEX IF NOT EXISTS ix_service_requests_due_active
    ON service_requests(due_date)
    WHERE status IN ('New','InProgress');

-- A UNIQUE constraint already creates an index for users.login.
DROP INDEX IF EXISTS users_login_idx;

COMMIT;
