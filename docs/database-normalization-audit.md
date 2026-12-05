# Аудит нормализации и производительности PostgreSQL

## Область аудита
Проверена логическая схема приложения: `users`, `service_zones`, `atms`, `request_types`, `fault_types`, `service_requests`. Аудит выполнен по DDL, SQL-запросам API и функциональным зависимостям. Данные работающей пользовательской БД и планы `EXPLAIN ANALYZE` не были доступны, поэтому выводы о фактической кардинальности и времени выполнения требуют проверки на целевой базе.

## Результат
| Таблица | 1НФ | 2НФ | 3НФ | Обоснование |
|---|---|---|---|---|
| users | Да | Да | Да | Суррогатный PK; login уникален; атрибуты описывают пользователя |
| service_zones | Да | Да | Да | PK и уникальная пара город/название |
| request_types | Да | Да | Да | Справочник кодов и наименований |
| fault_types | Да | Да | Да | Норматив зависит от отдельного вида работ, а не дублируется в заявке |
| atms | Да | Да | Да* | Участок вынесен по FK; интервал индивидуален. Плановая дата ТО является поддерживаемым оперативным значением |
| service_requests | Да | Да | Да* | Виды работ вынесены в справочник; repair_minutes — исторический снимок, используемый для воспроизводимости срока |

Звёздочка означает, что для исторического снимка и плановой даты ТО явно зафиксировано назначение и правило обновления. Если требуется строгая теоретическая схема без снимков, эти поля можно вычислять, но это усложнит воспроизводимость исторических расчётов и оперативные выборки.

## Основные функциональные зависимости
- `users.id -> login, full_name, role, password_hash, created_at, is_active`; `login` также является альтернативным уникальным ключом.
- `service_zones.id -> name, city`; дополнительно `(city,name)` уникально.
- `atms.id -> number, model, address, zone_id, coordinates, status, maintenance_interval_days, maintenance dates`.
- `request_types.id -> code, name`.
- `fault_types.id -> code, name, request_type_id, standard_repair_minutes, is_active`.
- `service_requests.id -> number, title, description, status, atm_id, user references, timestamps, type_id, fault_type_id, repair_minutes, due_date`.

## Индексы
Индексы на PK/UNIQUE создаются PostgreSQL автоматически. Дополнительные индексы должны соответствовать фильтрам и JOIN:
- `service_requests(assignee_user_id,status,created_at DESC)` — список заявок инженера; одиночный `requests_assignee_idx` удалён как избыточный;
- частичный `service_requests(due_date) WHERE status IN ('New','InProgress')` — просроченные активные заявки;
- `service_requests(atm_id)` — история заявок по банкомату;
- `service_requests(fault_type_id)` — соединение со справочником;
- `atms(next_maintenance_date) WHERE deleted_at IS NULL` — наступившее ТО;
- `atms(latitude,longitude)` — географические выборки, если используются фильтры по координатам.

Не следует индексировать низкоселективные поля вроде статуса без измерений. Индексы увеличивают стоимость INSERT/UPDATE и расход диска.

## Проверки после миграции
```sql
-- Не должно быть заявок без ссылки на вид работ.
SELECT COUNT(*) FROM service_requests WHERE fault_type_id IS NULL;

-- Проверка ссылочной целостности справочника.
SELECT COUNT(*)
FROM service_requests sr
LEFT JOIN fault_types ft ON ft.id=sr.fault_type_id
WHERE ft.id IS NULL;

-- Проверка дублей участков.
SELECT city,name,COUNT(*)
FROM service_zones
GROUP BY city,name
HAVING COUNT(*) > 1;

-- Проверка распределения типов работ.
SELECT rt.code, ft.name, COUNT(*)
FROM service_requests sr
JOIN fault_types ft ON ft.id=sr.fault_type_id
JOIN request_types rt ON rt.id=ft.request_type_id
GROUP BY rt.code,ft.name
ORDER BY rt.code,ft.name;
```

## Проверка производительности
Для ключевых запросов API следует снять план на тестовой/резервной копии:
```sql
EXPLAIN (ANALYZE, BUFFERS)
SELECT id, number, title, status, created_at
FROM service_requests
WHERE assignee_user_id = 1 AND status IN ('New','InProgress')
ORDER BY created_at DESC;
```
Сравнить фактическое время, количество прочитанных строк, `Buffers`, использование индексов и оценку планировщика. Нормализация повышает целостность и уменьшает дублирование, но сама по себе не гарантирует ускорения; ускорение подтверждается только измерениями.
