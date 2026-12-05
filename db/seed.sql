
-- =====================================================
-- НАЧАЛЬНЫЕ ДАННЫЕ
-- =====================================================

-- 1. Участки обслуживания

INSERT INTO service_zones (name, city)
VALUES
    ('Центральный', 'Москва'),
    ('Северный', 'Санкт-Петербург')
ON CONFLICT DO NOTHING;

-- 2. Пользователи

INSERT INTO users (login, full_name, role)
VALUES
    ('dispatcher1', 'Иванов И.И.', 'Dispatcher'),
    ('engineer1', 'Петров П.П.', 'Engineer'),
    ('engineer2', 'Сидоров С.С.', 'Engineer')
ON CONFLICT (login) DO NOTHING;

-- 3. Типы заявок

INSERT INTO request_types (id, code, name)
VALUES
    (1, 'Scheduled', 'Плановое ТО'),
    (2, 'Repair', 'Ремонт'),
    (3, 'CashCollection', 'Инкассация')
ON CONFLICT (id) DO UPDATE
SET
    code = EXCLUDED.code,
    name = EXCLUDED.name;

-- 4. Банкоматы

INSERT INTO atms (number, model, address, zone_id)
VALUES
    ('ATM-001', 'NCR SelfServ', 'ул. Тверская, 1', 1),
    ('ATM-002', 'Diebold Nixdorf', 'Невский пр., 10', 2)
ON CONFLICT (number) DO NOTHING;

-- 5. Заявки

INSERT INTO service_requests (
    number,
    title,
    description,
    status,
    type_id,
    due_date,
    atm_id,
    created_by_user_id,
    assignee_user_id
)
VALUES
(
    'SR-2026-001',
    'Плановое ТО',
    'Замена картриджей',
    'Closed',
    1,
    '2026-12-10 12:00:00+03',
    1,
    1,
    2
),
(
    'SR-2026-002',
    'Ремонт диспенсера',
    'Устранение замятия карты',
    'InProgress',
    2,
    '2026-12-12 15:00:00+03',
    1,
    1,
    3
),
(
    'SR-2026-003',
    'Инкассация',
    'Пополнение наличных',
    'New',
    3,
    '2026-12-15 10:00:00+03',
    2,
    1,
    NULL
),
(
    'SR-2026-004',
    'Ремонт экрана',
    'Замена поврежденного сенсорного экрана',
    'Cancelled',
    2,
    NULL,
    2,
    1,
    NULL
)
ON CONFLICT (number) DO NOTHING;
