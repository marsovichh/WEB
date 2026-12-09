-- =========================================================
-- ЛР9: Учебные запросы (фильтрация, сортировка, JOIN, GROUP BY)
-- =========================================================

-- 1. Фильтр + сортировка
SELECT id, number, title, status, created_at
FROM service_requests
WHERE status = 'Open'
ORDER BY created_at DESC;

-- 2. JOIN (Заявки и назначенные на них инженеры)
SELECT sr.id, sr.number, sr.title, u.login AS engineer_login, u.full_name AS engineer_name
FROM service_requests sr
JOIN users u ON sr.assignee_user_id = u.id;

-- 3. GROUP BY (Количество заявок по статусам)
SELECT status, COUNT(*) AS tickets_count
FROM service_requests
GROUP BY status;


-- =========================================================
-- ЛР12: Сквозная проверка одной заявки (замените 17 на актуальный ID)
-- =========================================================

SELECT
    id,
    number,
    title,
    status,
    assignee_user_id,
    atm_id,
    created_at,
    assigned_at,
    due_date
FROM service_requests
WHERE id = 17;

-- Дополнительная проверка связанного инженера и банкомата
SELECT
    sr.id,
    sr.number,
    sr.title,
    sr.status,
    u.id AS engineer_id,
    u.login AS engineer_login,
    u.full_name AS engineer_name,
    a.number AS atm_number,
    a.address AS atm_address
FROM service_requests sr
LEFT JOIN users u ON u.id = sr.assignee_user_id
JOIN atms a ON a.id = sr.atm_id
WHERE sr.id = 17;


-- =========================================================
-- Проверка ограничения CHECK (ЛР8.7)
-- Демонстрация отказа при попытке вставить запрещённый статус 'Done'.
-- При целостной схеме этот INSERT вызовет ошибку CHECK constraint violation.
-- (Строка закомментирована, чтобы скрипт можно было выполнить целиком без сбоев).
-- =========================================================

-- INSERT INTO service_requests (number, title, status, atm_id, created_at)
-- VALUES ('TEST-CHECK-26', 'Проверка CHECK', 'Done', 1, NOW());


-- =========================================================
-- Диагностический запрос (ЛР8.7)
-- Проверяет наличие заявок с запрещённым статусом. 
-- На здоровой схеме запрос должен вернуть 0 строк (пустой результат).
-- =========================================================

SELECT id, number, status 
FROM service_requests 
WHERE status NOT IN ('Open', 'In Progress', 'Resolved', 'Closed'); 
-- *Примечание: замените список разрешенных статусов на те, что указаны в вашем CHECK-ограничении в миграциях.*