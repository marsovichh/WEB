-- Обновление интерфейса главной страницы, Казань и нормативов времени по неисправностям.
-- Выполнять один раз в pgAdmin в базе course_atm.

ALTER TABLE service_requests ADD COLUMN IF NOT EXISTS fault_type VARCHAR(120) NOT NULL DEFAULT 'Общая неисправность';
ALTER TABLE service_requests ADD COLUMN IF NOT EXISTS repair_minutes INT NOT NULL DEFAULT 60;

-- Для ранее созданных заявок переносим оценку из старого параметра банкомата.
UPDATE service_requests sr
SET repair_minutes = COALESCE(a.estimated_repair_minutes, 60)
FROM atms a
WHERE a.id = sr.atm_id AND (sr.repair_minutes IS NULL OR sr.repair_minutes = 60);

INSERT INTO service_zones(name, city)
SELECT v.name, 'Казань'
FROM (VALUES ('Центральный'), ('Советский'), ('Приволжский'), ('Московский'), ('Кировский'), ('Авиастроительный'), ('Вахитовский'), ('Ново-Савиновский')) AS v(name)
WHERE NOT EXISTS (SELECT 1 FROM service_zones z WHERE z.name=v.name AND z.city='Казань');

-- Переносим только демонстрационные записи, добавленные исходным seed.sql.
UPDATE atms SET address='улица Баумана, 1, Казань', latitude=55.7903, longitude=49.1115,
    zone_id=(SELECT id FROM service_zones WHERE name='Центральный' AND city='Казань' ORDER BY id LIMIT 1)
WHERE number='ATM-001' AND address='Тверская улица, 1, Москва';
UPDATE atms SET address='улица Кремлёвская, 2, Казань', latitude=55.7963, longitude=49.1088,
    zone_id=(SELECT id FROM service_zones WHERE name='Центральный' AND city='Казань' ORDER BY id LIMIT 1)
WHERE number='ATM-002' AND address='Охотный Ряд, 2, Москва';
UPDATE atms SET address='улица Петербургская, 10, Казань', latitude=55.7850, longitude=49.1230,
    zone_id=(SELECT id FROM service_zones WHERE name='Вахитовский' AND city='Казань' ORDER BY id LIMIT 1)
WHERE number='ATM-003' AND address='Ленинградский проспект, 10, Москва';

CREATE INDEX IF NOT EXISTS requests_repair_minutes_idx ON service_requests(repair_minutes);
