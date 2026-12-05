
-- =====================================================
-- СХЕМА БАЗЫ ДАННЫХ
-- Система управления обслуживанием банкоматной сети
-- PostgreSQL
-- =====================================================

-- 1. Участки обслуживания

CREATE TABLE IF NOT EXISTS service_zones (
    id SERIAL PRIMARY KEY,
    name VARCHAR(100) NOT NULL,
    city VARCHAR(100) NOT NULL
);

-- 2. Пользователи

CREATE TABLE IF NOT EXISTS users (
    id SERIAL PRIMARY KEY,
    login VARCHAR(50) UNIQUE NOT NULL,
    full_name VARCHAR(100) NOT NULL,
    role VARCHAR(20) NOT NULL
        CHECK (role IN ('Dispatcher', 'Engineer'))
);

-- 3. Справочник типов заявок

CREATE TABLE IF NOT EXISTS request_types (
    id SMALLINT PRIMARY KEY,
    code VARCHAR(30) UNIQUE NOT NULL,
    name VARCHAR(100) NOT NULL
);

-- 4. Банкоматы

CREATE TABLE IF NOT EXISTS atms (
    id SERIAL PRIMARY KEY,
    number VARCHAR(50) UNIQUE NOT NULL,
    model VARCHAR(100) NOT NULL,
    address VARCHAR(255) NOT NULL,
    zone_id INT NOT NULL
        REFERENCES service_zones(id)
);

-- 5. Заявки на обслуживание

CREATE TABLE IF NOT EXISTS service_requests (
    id SERIAL PRIMARY KEY,
    number VARCHAR(50) UNIQUE NOT NULL,
    title VARCHAR(80) NOT NULL
        CHECK (char_length(title) >= 5),
    description TEXT NOT NULL,
    status VARCHAR(20) NOT NULL
        CHECK (
            status IN (
                'New',
                'InProgress',
                'Closed',
                'Cancelled'
            )
        ),
    atm_id INT NOT NULL
        REFERENCES atms(id),
    created_by_user_id INT NOT NULL
        REFERENCES users(id),
    assignee_user_id INT
        REFERENCES users(id),
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- =====================================================
-- 6. Добавление недостающих полей
-- =====================================================

-- Тип заявки
ALTER TABLE service_requests
    ADD COLUMN IF NOT EXISTS type_id SMALLINT;

-- Срок выполнения
ALTER TABLE service_requests
    ADD COLUMN IF NOT EXISTS due_date TIMESTAMPTZ;

-- =====================================================
-- 7. Заполнение справочника типов
-- =====================================================

INSERT INTO request_types (id, code, name)
VALUES
    (1, 'Scheduled', 'Плановое ТО'),
    (2, 'Repair', 'Ремонт'),
    (3, 'CashCollection', 'Инкассация')
ON CONFLICT (id) DO UPDATE
SET
    code = EXCLUDED.code,
    name = EXCLUDED.name;

-- =====================================================
-- 8. Заполнение типа для старых заявок
-- =====================================================

-- Старым заявкам назначается тип Scheduled,
-- если тип ранее не был указан.

UPDATE service_requests
SET type_id = 1
WHERE type_id IS NULL;

-- Теперь тип обязателен
ALTER TABLE service_requests
    ALTER COLUMN type_id SET NOT NULL;

-- =====================================================
-- 9. Создание внешнего ключа
-- =====================================================

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1
        FROM pg_constraint
        WHERE conname = 'fk_service_requests_request_types'
          AND conrelid = 'service_requests'::regclass
    ) THEN
        ALTER TABLE service_requests
            ADD CONSTRAINT fk_service_requests_request_types
            FOREIGN KEY (type_id)
            REFERENCES request_types(id);
    END IF;
END
$$;

-- =====================================================
-- 10. Индексы
-- =====================================================

CREATE INDEX IF NOT EXISTS requests_status_idx
    ON service_requests(status);

CREATE INDEX IF NOT EXISTS requests_atm_id_idx
    ON service_requests(atm_id);

-- Индексы для ускорения фильтрации и сортировки заявок
CREATE INDEX IF NOT EXISTS requests_assignee_idx
    ON service_requests (assignee_user_id);

CREATE INDEX IF NOT EXISTS requests_created_by_idx
    ON service_requests (created_by_user_id);

CREATE INDEX IF NOT EXISTS requests_created_at_idx
    ON service_requests (created_at DESC);

CREATE INDEX IF NOT EXISTS requests_type_id_idx
    ON service_requests(type_id);

CREATE INDEX IF NOT EXISTS requests_due_date_idx
    ON service_requests(due_date);
