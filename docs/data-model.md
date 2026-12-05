# Логическая модель данных

## Сущности и атрибуты
- `users`: `id` (PK), `login` (UNIQUE), `full_name`, `role`, `password_hash`, `created_at`, `is_active`.
- `service_zones`: `id` (PK), `name`, `city`; уникальность пары `(city,name)`.
- `atms`: `id` (PK), `number` (UNIQUE), `model`, `address`, `zone_id` (FK), `latitude`, `longitude`, `status`, `deleted_at`, `out_of_service_since`, `last_maintenance_date`, `next_maintenance_date`, `maintenance_interval_days`.
- `request_types`: `id` (PK), `code` (UNIQUE), `name`.
- `fault_types`: `id` (PK), `code` (UNIQUE), `name` (UNIQUE), `request_type_id` (FK), `standard_repair_minutes`, `is_active`, `created_at`.
- `service_requests`: `id` (PK), `number` (UNIQUE), `title`, `description`, `status`, `atm_id` (FK), `created_by_user_id` (FK), `assignee_user_id` (FK), `assigned_at`, `created_at`, `completed_at`, `completed_by_user_id` (FK), `type_id` (FK), `fault_type_id` (FK), `repair_minutes` (снимок норматива), `due_date`.

## Связи
- `service_zones` 1:N `atms`.
- `atms` 1:N `service_requests`.
- `users` 1:N `service_requests` по ролям автора, назначенного исполнителя и фактического исполнителя.
- `request_types` 1:N `fault_types`.
- `fault_types` 1:N `service_requests`.

## Нормализация
Справочник `fault_types` устраняет повторное хранение наименования неисправности и её нормативного времени в каждой заявке. `service_requests.fault_type_id` ссылается на справочник. `repair_minutes` намеренно остаётся историческим снимком значения на момент создания заявки: он фиксирует норматив, по которому был рассчитан `due_date`, и не должен автоматически изменяться при последующем редактировании справочника.

`atms.maintenance_interval_days` — индивидуальный параметр оборудования. `next_maintenance_date` сохраняется как плановая дата для индексируемой выборки просроченного ТО и обновляется серверной бизнес-операцией при завершении обслуживания.

## Нормальные формы
- **1НФ:** поля содержат атомарные значения; списки заявок и неисправностей не хранятся в одной ячейке.
- **2НФ:** таблицы используют простые суррогатные первичные ключи; неключевые поля зависят от полного ключа.
- **3НФ:** атрибуты справочника неисправностей вынесены в `fault_types`; заявка хранит только ссылку и исторический снимок нормативного времени. Участок хранится отдельно от банкомата. Для `service_zones` применяется уникальность `(city,name)`.

## Исторические и вычисляемые данные
`repair_minutes` — осознанный исторический снимок, а не актуальный справочный норматив. `next_maintenance_date` — поддерживаемое плановое значение, используемое для оперативного поиска; источник расчёта — дата последнего ТО и индивидуальный интервал.
