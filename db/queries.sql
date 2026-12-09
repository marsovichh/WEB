-- Сквозная проверка одной заявки для ЛР12.
-- После создания заявки замените 17 ниже на фактический ID из ответа POST /api/tickets.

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

-- Дополнительная проверка связанного инженера и банкомата для того же ID.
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

-- Демонстрация отказа CHECK-ограничения.
-- Раскомментируйте и выполните запрос ниже: он должен завершиться ошибкой,
-- так как статус 'Done' запрещён ограничением CHECK на колонке status.
-- (Для отчёта по ЛР достаточно приложить текст ошибки.)
-- INSERT INTO service_requests (number, title, status, atm_id, created_at)
-- VALUES ('TEST-CHECK-26', 'Проверка CHECK', 'Done', 1, NOW());