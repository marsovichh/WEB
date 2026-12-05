
-- =====================================================
-- 8.1. Получение новых заявок
-- =====================================================

SELECT
    number,
    title,
    status,
    type_id,
    due_date,
    created_at
FROM service_requests
WHERE status = 'New'
ORDER BY created_at DESC;


-- =====================================================
-- 8.2. Объединение заявок и типов
-- =====================================================

SELECT
    sr.number,
    sr.title,
    rt.code AS type,
    rt.name AS type_name,
    sr.status,
    sr.due_date
FROM service_requests sr
JOIN request_types rt
    ON rt.id = sr.type_id
ORDER BY sr.created_at DESC;


-- =====================================================
-- 8.3. Объединение заявок и банкоматов
-- =====================================================

SELECT
    sr.number,
    sr.title,
    a.number AS atm_number,
    a.address AS atm_address,
    sr.status,
    sr.due_date
FROM service_requests sr
JOIN atms a
    ON a.id = sr.atm_id
ORDER BY sr.created_at DESC;


-- =====================================================
-- 8.4. Количество заявок по статусам
-- =====================================================

SELECT
    status,
    COUNT(*) AS request_count
FROM service_requests
GROUP BY status
ORDER BY status;


-- =====================================================
-- 8.5. Количество заявок по типам
-- =====================================================

SELECT
    rt.name AS request_type,
    COUNT(sr.id) AS request_count
FROM request_types rt
LEFT JOIN service_requests sr
    ON sr.type_id = rt.id
GROUP BY rt.id, rt.name
ORDER BY rt.id;


-- =====================================================
-- 8.6. Заявки с указанным сроком выполнения
-- =====================================================

SELECT
    number,
    title,
    due_date
FROM service_requests
WHERE due_date IS NOT NULL
ORDER BY due_date;
