# Проверки после обновления

## Перед запуском
1. Сделать резервную копию PostgreSQL.
2. Для старой схемы выполнить миграцию `db/migrations/007_fault_types_normalization.sql` один раз.
3. Выполнить `db/schema.sql`, затем `db/seed.sql`.
4. В `backend/appsettings.json` проверить пароль PostgreSQL и JWT key.
5. В `backend/` выполнить `dotnet restore`, `dotnet build`, `dotnet run`.
6. В `frontend/` выполнить `npm ci`, `npm run dev`.

## Ручные проверки API
- `GET /health` возвращает `200`.
- `GET /health/database` возвращает `200` при доступной PostgreSQL.
- Вход с корректными учётными данными возвращает JWT; неверный пароль возвращает ProblemDetails `401`.
- Admin: `GET /api/home`, `GET /api/users`, `GET /api/atms`, `GET /api/tickets/fault-types`.
- Admin: `GET /api/lab10/atms` и `GET /api/lab10/request-statistics` подтверждают LINQ-запросы через EF Core.
- Admin: создание заявки с действующим `faultTypeId`; неизвестный вид работ возвращает ProblemDetails `400` или `404`.
- Admin: повторная регистрация занятого логина возвращает ProblemDetails `409`.
- Engineer: `GET /api/tickets` возвращает только назначенные ему заявки.
- Engineer: попытка изменить чужую заявку возвращает `403`.
- Engineer: закрытие своей заявки сохраняет `completed_at` и `completed_by_user_id`.
- Неавторизованный запрос к защищённому endpoint возвращает `401`.

## Проверки SQL
Выполнить диагностический запрос 8.7 из `db/queries.sql`: он должен вернуть пустой набор. Проверить планы ключевых выборок через `EXPLAIN (ANALYZE, BUFFERS)` на тестовой копии БД.

## Ограничения текущей проверки
Автоматическая сборка .NET и интеграционные тесты требуют локальных .NET SDK и PostgreSQL. В среде подготовки архива они недоступны; поэтому эти команды и сценарии необходимо выполнить перед закрытием соответствующих GitHub Issues.
