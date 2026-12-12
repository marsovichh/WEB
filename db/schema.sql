-- =====================================================
-- ATM SERVICE MANAGEMENT: схема PostgreSQL
-- Безопасно выполнять повторно на существующей БД проекта.
-- =====================================================

CREATE TABLE IF NOT EXISTS service_zones (
    id SERIAL PRIMARY KEY,
    name VARCHAR(100) NOT NULL,
    city VARCHAR(100) NOT NULL
);

CREATE TABLE IF NOT EXISTS users (
    id SERIAL PRIMARY KEY,
    login VARCHAR(50) UNIQUE NOT NULL,
    full_name VARCHAR(100) NOT NULL,
    role VARCHAR(20) NOT NULL,
    password_hash VARCHAR(255),
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    is_active BOOLEAN NOT NULL DEFAULT TRUE
);

ALTER TABLE users ADD COLUMN IF NOT EXISTS password_hash VARCHAR(255);
ALTER TABLE users ADD COLUMN IF NOT EXISTS created_at TIMESTAMPTZ NOT NULL DEFAULT NOW();
ALTER TABLE users ADD COLUMN IF NOT EXISTS is_active BOOLEAN NOT NULL DEFAULT TRUE;

-- Удаляем старое CHECK-ограничение роли перед преобразованием устаревших строк Dispatcher.
DO $$ DECLARE c RECORD; BEGIN
    FOR c IN SELECT conname FROM pg_constraint WHERE conrelid='users'::regclass AND contype='c'
    LOOP EXECUTE format('ALTER TABLE users DROP CONSTRAINT %I', c.conname); END LOOP;
END $$;
UPDATE users SET role='Admin' WHERE role='Dispatcher';
ALTER TABLE users ADD CONSTRAINT users_role_check CHECK (role IN ('Admin','Engineer'));

CREATE TABLE IF NOT EXISTS request_types (
    id SMALLINT PRIMARY KEY,
    code VARCHAR(30) UNIQUE NOT NULL,
    name VARCHAR(100) NOT NULL
);

CREATE TABLE IF NOT EXISTS fault_types (
    id SERIAL PRIMARY KEY,
    code VARCHAR(40) NOT NULL UNIQUE,
    name VARCHAR(120) NOT NULL UNIQUE,
    request_type_id SMALLINT NOT NULL REFERENCES request_types(id),
    standard_repair_minutes INTEGER NOT NULL CHECK (standard_repair_minutes > 0),
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS atms (
    id SERIAL PRIMARY KEY,
    number VARCHAR(50) UNIQUE NOT NULL,
    model VARCHAR(100) NOT NULL,
    address VARCHAR(255) NOT NULL,
    zone_id INT NOT NULL REFERENCES service_zones(id),
    latitude DOUBLE PRECISION,
    longitude DOUBLE PRECISION,
    status VARCHAR(30) NOT NULL DEFAULT 'Operational',
    deleted_at TIMESTAMPTZ,
    out_of_service_since TIMESTAMPTZ,
    last_maintenance_date TIMESTAMPTZ,
    next_maintenance_date TIMESTAMPTZ,
    maintenance_interval_days INT NOT NULL DEFAULT 30 CHECK (maintenance_interval_days > 0)
);

ALTER TABLE atms ADD COLUMN IF NOT EXISTS latitude DOUBLE PRECISION;
ALTER TABLE atms ADD COLUMN IF NOT EXISTS longitude DOUBLE PRECISION;
ALTER TABLE atms ADD COLUMN IF NOT EXISTS status VARCHAR(30) NOT NULL DEFAULT 'Operational';
ALTER TABLE atms ADD COLUMN IF NOT EXISTS deleted_at TIMESTAMPTZ;
ALTER TABLE atms ADD COLUMN IF NOT EXISTS out_of_service_since TIMESTAMPTZ;
ALTER TABLE atms ADD COLUMN IF NOT EXISTS last_maintenance_date TIMESTAMPTZ;
ALTER TABLE atms ADD COLUMN IF NOT EXISTS next_maintenance_date TIMESTAMPTZ;
ALTER TABLE atms ADD COLUMN IF NOT EXISTS maintenance_interval_days INT NOT NULL DEFAULT 30;
ALTER TABLE atms DROP COLUMN IF EXISTS estimated_repair_minutes;
ALTER TABLE atms ALTER COLUMN address TYPE VARCHAR(255);

DO $$ DECLARE c RECORD; BEGIN
    FOR c IN SELECT conname FROM pg_constraint WHERE conrelid='atms'::regclass AND contype='c' AND conname='atms_status_check'
    LOOP EXECUTE format('ALTER TABLE atms DROP CONSTRAINT %I', c.conname); END LOOP;
END $$;
ALTER TABLE atms ADD CONSTRAINT atms_status_check CHECK (status IN ('Operational','NeedsMaintenance','UnderRepair','OutOfService'));

CREATE TABLE IF NOT EXISTS service_requests (
    id SERIAL PRIMARY KEY,
    number VARCHAR(50) UNIQUE NOT NULL,
    title VARCHAR(80) NOT NULL CHECK (char_length(title) >= 5),
    description TEXT NOT NULL,
    -- ВНИМАНИЕ: При изменении списка статусов обязательно обновите queries.sql (ЛР9, ЛР12)
    status VARCHAR(20) NOT NULL CHECK (status IN ('New','InProgress','Closed','Cancelled')),
    atm_id INT NOT NULL REFERENCES atms(id),
    created_by_user_id INT NOT NULL REFERENCES users(id),
    assignee_user_id INT REFERENCES users(id),
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    completed_at TIMESTAMPTZ,
    type_id SMALLINT,
    due_date TIMESTAMPTZ,
    assigned_at TIMESTAMPTZ,
    completed_by_user_id INT REFERENCES users(id),
    repair_minutes INT NOT NULL DEFAULT 60,
    fault_type_id INT REFERENCES fault_types(id)
);

ALTER TABLE service_requests ADD COLUMN IF NOT EXISTS type_id SMALLINT;
ALTER TABLE service_requests ADD COLUMN IF NOT EXISTS due_date TIMESTAMPTZ;
ALTER TABLE service_requests ADD COLUMN IF NOT EXISTS completed_at TIMESTAMPTZ;
ALTER TABLE service_requests ADD COLUMN IF NOT EXISTS assigned_at TIMESTAMPTZ;
ALTER TABLE service_requests ADD COLUMN IF NOT EXISTS completed_by_user_id INT REFERENCES users(id);
ALTER TABLE service_requests ADD COLUMN IF NOT EXISTS repair_minutes INT NOT NULL DEFAULT 60;
ALTER TABLE service_requests ADD COLUMN IF NOT EXISTS fault_type_id INT REFERENCES fault_types(id);

INSERT INTO request_types(id,code,name) VALUES
    (1,'Scheduled','Плановое техническое обслуживание'),
    (2,'Repair','Ремонт')
ON CONFLICT (id) DO UPDATE SET code=EXCLUDED.code,name=EXCLUDED.name;

INSERT INTO fault_types(code,name,request_type_id,standard_repair_minutes) VALUES
 ('SOFTWARE_FAILURE','Сбой программного обеспечения',2,30),
 ('PROCESSING_CONNECTION','Проблема связи с процессинговым центром',2,40),
 ('DISPLAY_KEYBOARD','Неисправность дисплея или клавиатуры',2,45),
 ('CARD_READER','Неисправность картридера',2,60),
 ('POWER_FAILURE','Сбой электропитания',2,60),
 ('CASH_DISPENSER','Неисправность диспенсера',2,120),
 ('CASH_JAM','Замятие банкнот',2,45),
 ('SCHEDULED_MAINTENANCE','Плановое техническое обслуживание',1,90)
ON CONFLICT (code) DO UPDATE SET name=EXCLUDED.name,request_type_id=EXCLUDED.request_type_id,standard_repair_minutes=EXCLUDED.standard_repair_minutes,is_active=TRUE;

-- Устаревшие заявки на инкассацию переклассифицируются в ремонт для сохранения записей.
UPDATE service_requests SET type_id=2 WHERE type_id=3;
UPDATE service_requests SET type_id=1 WHERE type_id IS NULL;
ALTER TABLE service_requests ALTER COLUMN type_id SET NOT NULL;

DO $$ BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_service_requests_request_types' AND conrelid='service_requests'::regclass) THEN
        ALTER TABLE service_requests ADD CONSTRAINT fk_service_requests_request_types FOREIGN KEY(type_id) REFERENCES request_types(id);
    END IF;
END $$;

DELETE FROM request_types WHERE code='CashCollection' OR id=3;

INSERT INTO fault_types(code,name,request_type_id,standard_repair_minutes) VALUES ('LEGACY_GENERAL','Общая неисправность',2,60) ON CONFLICT (code) DO NOTHING;
UPDATE service_requests SET fault_type_id=(SELECT id FROM fault_types WHERE code='LEGACY_GENERAL') WHERE fault_type_id IS NULL;
ALTER TABLE service_requests ALTER COLUMN fault_type_id SET NOT NULL;
ALTER TABLE service_requests DROP COLUMN IF EXISTS fault_type;


-- Предотвращаем дублирование записей справочника зон обслуживания без молчаливого слияния связанных строк.
DO $$ BEGIN
    IF EXISTS (SELECT 1 FROM service_zones GROUP BY city,name HAVING COUNT(*) > 1) THEN
        RAISE NOTICE 'Duplicate service_zones(city,name) exist; unique index skipped for manual review.';
    ELSE
        CREATE UNIQUE INDEX IF NOT EXISTS ux_service_zones_city_name ON service_zones(city,name);
    END IF;
END $$;

-- users.login UNIQUE уже создаёт свой индекс; избегаем лишнего дубликата.
DROP INDEX IF EXISTS users_login_idx;
-- Составной индекс начинается с assignee_user_id и заменяет старый односоставный индекс.
DROP INDEX IF EXISTS requests_assignee_idx;
CREATE INDEX IF NOT EXISTS requests_status_idx ON service_requests(status);
CREATE INDEX IF NOT EXISTS requests_atm_id_idx ON service_requests(atm_id);
CREATE INDEX IF NOT EXISTS requests_assignee_idx ON service_requests(assignee_user_id);
CREATE INDEX IF NOT EXISTS requests_created_by_idx ON service_requests(created_by_user_id);
CREATE INDEX IF NOT EXISTS requests_created_at_idx ON service_requests(created_at DESC);
CREATE INDEX IF NOT EXISTS requests_type_id_idx ON service_requests(type_id);
CREATE INDEX IF NOT EXISTS requests_due_date_idx ON service_requests(due_date);
CREATE INDEX IF NOT EXISTS ix_service_requests_fault_type_id ON service_requests(fault_type_id);
CREATE INDEX IF NOT EXISTS ix_service_requests_assignee_status_created ON service_requests(assignee_user_id,status,created_at DESC);
CREATE INDEX IF NOT EXISTS ix_service_requests_due_active ON service_requests(due_date) WHERE status IN ('New','InProgress');
CREATE INDEX IF NOT EXISTS atms_location_idx ON atms(latitude,longitude);
CREATE INDEX IF NOT EXISTS atms_next_maintenance_idx ON atms(next_maintenance_date) WHERE deleted_at IS NULL;
CREATE INDEX IF NOT EXISTS atms_deleted_idx ON atms(deleted_at);

-- Корректно выставляем последовательность, если устаревшие строки вставлялись с явными ID.
SELECT setval(pg_get_serial_sequence('service_requests','id'), GREATEST(COALESCE((SELECT MAX(id) FROM service_requests),1),1), EXISTS(SELECT 1 FROM service_requests));