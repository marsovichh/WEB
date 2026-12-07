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
