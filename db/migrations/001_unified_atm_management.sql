-- =====================================================
-- ATM SERVICE MANAGEMENT: PostgreSQL schema
-- Safe to execute repeatedly against an existing project DB.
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
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

ALTER TABLE users ADD COLUMN IF NOT EXISTS password_hash VARCHAR(255);
ALTER TABLE users ADD COLUMN IF NOT EXISTS created_at TIMESTAMPTZ NOT NULL DEFAULT NOW();

-- Remove the old role CHECK before converting legacy Dispatcher rows.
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
    maintenance_interval_days INT NOT NULL DEFAULT 30 CHECK (maintenance_interval_days > 0),
    estimated_repair_minutes INT NOT NULL DEFAULT 90 CHECK (estimated_repair_minutes > 0)
);

ALTER TABLE atms ADD COLUMN IF NOT EXISTS latitude DOUBLE PRECISION;
ALTER TABLE atms ADD COLUMN IF NOT EXISTS longitude DOUBLE PRECISION;
ALTER TABLE atms ADD COLUMN IF NOT EXISTS status VARCHAR(30) NOT NULL DEFAULT 'Operational';
ALTER TABLE atms ADD COLUMN IF NOT EXISTS deleted_at TIMESTAMPTZ;
ALTER TABLE atms ADD COLUMN IF NOT EXISTS out_of_service_since TIMESTAMPTZ;
ALTER TABLE atms ADD COLUMN IF NOT EXISTS last_maintenance_date TIMESTAMPTZ;
ALTER TABLE atms ADD COLUMN IF NOT EXISTS next_maintenance_date TIMESTAMPTZ;
ALTER TABLE atms ADD COLUMN IF NOT EXISTS maintenance_interval_days INT NOT NULL DEFAULT 30;
ALTER TABLE atms ADD COLUMN IF NOT EXISTS estimated_repair_minutes INT NOT NULL DEFAULT 90;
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
    status VARCHAR(20) NOT NULL CHECK (status IN ('New','InProgress','Closed','Cancelled')),
    atm_id INT NOT NULL REFERENCES atms(id),
    created_by_user_id INT NOT NULL REFERENCES users(id),
    assignee_user_id INT REFERENCES users(id),
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    completed_at TIMESTAMPTZ,
    type_id SMALLINT,
    due_date TIMESTAMPTZ
);

ALTER TABLE service_requests ADD COLUMN IF NOT EXISTS type_id SMALLINT;
ALTER TABLE service_requests ADD COLUMN IF NOT EXISTS due_date TIMESTAMPTZ;
ALTER TABLE service_requests ADD COLUMN IF NOT EXISTS completed_at TIMESTAMPTZ;

INSERT INTO request_types(id,code,name) VALUES
    (1,'Scheduled','Плановое техническое обслуживание'),
    (2,'Repair','Ремонт')
ON CONFLICT (id) DO UPDATE SET code=EXCLUDED.code,name=EXCLUDED.name;

-- Legacy collection requests are reclassified as repair to preserve records.
UPDATE service_requests SET type_id=2 WHERE type_id=3;
UPDATE service_requests SET type_id=1 WHERE type_id IS NULL;
ALTER TABLE service_requests ALTER COLUMN type_id SET NOT NULL;

DO $$ BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='fk_service_requests_request_types' AND conrelid='service_requests'::regclass) THEN
        ALTER TABLE service_requests ADD CONSTRAINT fk_service_requests_request_types FOREIGN KEY(type_id) REFERENCES request_types(id);
    END IF;
END $$;

DELETE FROM request_types WHERE code='CashCollection' OR id=3;

CREATE INDEX IF NOT EXISTS users_login_idx ON users(login);
CREATE INDEX IF NOT EXISTS requests_status_idx ON service_requests(status);
CREATE INDEX IF NOT EXISTS requests_atm_id_idx ON service_requests(atm_id);
CREATE INDEX IF NOT EXISTS requests_assignee_idx ON service_requests(assignee_user_id);
CREATE INDEX IF NOT EXISTS requests_created_by_idx ON service_requests(created_by_user_id);
CREATE INDEX IF NOT EXISTS requests_created_at_idx ON service_requests(created_at DESC);
CREATE INDEX IF NOT EXISTS requests_type_id_idx ON service_requests(type_id);
CREATE INDEX IF NOT EXISTS requests_due_date_idx ON service_requests(due_date);
CREATE INDEX IF NOT EXISTS atms_location_idx ON atms(latitude,longitude);
CREATE INDEX IF NOT EXISTS atms_next_maintenance_idx ON atms(next_maintenance_date) WHERE deleted_at IS NULL;
CREATE INDEX IF NOT EXISTS atms_deleted_idx ON atms(deleted_at);

-- Set the sequence correctly if legacy rows were inserted with explicit IDs.
SELECT setval(pg_get_serial_sequence('service_requests','id'), GREATEST(COALESCE((SELECT MAX(id) FROM service_requests),1),1), EXISTS(SELECT 1 FROM service_requests));
