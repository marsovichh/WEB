# Лабораторная работа 10. Entity Framework Core и PostgreSQL

## Цель работы
Подключить Entity Framework Core к PostgreSQL, описать отображение существующей модели данных, использовать LINQ для выборки и агрегирования, подготовить проект к управлению схемой через миграции EF Core.

## Используемые средства
- .NET 8 / ASP.NET Core Web API;
- Entity Framework Core 8;
- Npgsql.EntityFrameworkCore.PostgreSQL 8;
- PostgreSQL;
- Swagger для проверки HTTP API.

## Контекст и отображение сущностей
Контекст `AtmDbContext` находится в `backend/Data/AtmDbContext.cs` и регистрируется в `Program.cs` через `AddDbContext`. Контекст отображает сущности пользователей, зон обслуживания, банкоматов, типов заявок, видов неисправностей и заявок на соответствующие таблицы PostgreSQL. Имена таблиц и столбцов заданы явно в `OnModelCreating`; там же описаны первичные и внешние ключи, уникальные индексы и индекс для выборки заявок инженера.

## Примеры LINQ и SQL

### Выборка активных банкоматов
LINQ (endpoint `GET /api/lab10/atms`):
```csharp
var rows = await db.Atms
    .AsNoTracking()
    .Where(x => x.DeletedAt == null)
    .OrderBy(x => x.Number)
    .Select(x => new { x.Id, x.Number, x.Model, x.Address, x.Status, x.Latitude, x.Longitude })
    .ToListAsync(cancellationToken);
```
Эквивалентный SQL по смыслу:
```sql
SELECT id, number, model, address, status, latitude, longitude
FROM atms
WHERE deleted_at IS NULL
ORDER BY number;
```
`Where` задаёт условие фильтрации, `OrderBy` — сортировку, `Select` — состав возвращаемых столбцов. EF Core переводит это выражение LINQ в SQL, который выполняется PostgreSQL. `AsNoTracking` отключает отслеживание изменений для операции чтения.

### Агрегирование заявок по статусам
Endpoint `GET /api/lab10/request-statistics` группирует записи по статусу и вычисляет количество заявок в каждой группе через `GroupBy` и `Count`.

## Конфигурация подключения и секреты
Пароль PostgreSQL, ключ JWT и пароль начального администратора не хранятся в `appsettings.json`. Для локальной разработки рекомендуется использовать User Secrets. Из каталога `backend` выполнить:
```bash
dotnet user-secrets init
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=course_atm;Username=postgres;Password=ВАШ_ПАРОЛЬ"
dotnet user-secrets set "Jwt:Key" "СЛУЧАЙНЫЙ_СЕКРЕТ_НЕ_КОРОЧЕ_32_БАЙТ"
dotnet user-secrets set "BootstrapAdmin:Password" "НАДЁЖНЫЙ_ПАРОЛЬ_АДМИНИСТРАТОРА"
```
Секреты не следует добавлять в Git. Альтернативный вариант — локальный `appsettings.Local.json` на основе `appsettings.Local.json.example`; сам локальный файл исключён из Git.

## Миграции EF Core
В проект добавлены пакеты `Microsoft.EntityFrameworkCore.Design` и `Microsoft.EntityFrameworkCore.Tools`. После настройки строки подключения и проверки модели миграцию следует создать из каталога `backend`:
```bash
dotnet tool install --global dotnet-ef --version 8.0.11
dotnet ef migrations add InitialCreate
dotnet ef database update
```

**Важно для существующей базы проекта.** Рабочая БД `course_atm` уже содержит таблицы и данные, созданные SQL-скриптами из `db/`. Поэтому `dotnet ef database update` с текущей `InitialCreate` нельзя запускать поверх этой БД: миграция попытается создать уже существующие таблицы. Для такой БД предусмотрен baseline-скрипт `docs/lab10-existing-db-baseline.sql`. Он проверяет наличие основных таблиц и затем регистрирует `20261205221220_InitialCreate` в `__EFMigrationsHistory`, не создавая и не изменяя прикладные таблицы. Запускать его можно только после проверки, что структура БД соответствует модели проекта, и после резервного копирования. После регистрации проверьте `dotnet ef migrations list`: `InitialCreate` должна отображаться как применённая. Для новой пустой тестовой БД baseline-скрипт не нужен — там выполняются `dotnet ef database update` и обычное применение миграций.

## API и проверка
EF Core демонстрируется двумя административными endpoint: `GET /api/lab10/atms` и `GET /api/lab10/request-statistics`. Основные endpoint заявок (`GET /api/tickets`, `GET /api/tickets/{id}`, `POST /api/tickets`, `PATCH /api/tickets/{id}/assignee`, `PATCH /api/tickets/{id}/status`) в данной версии проекта продолжают использовать существующий `TicketService` на параметризованных командах Npgsql. Поэтому лабораторная демонстрация EF Core не означает, что все операции API уже переведены на ORM. Контракт и бизнес-правила этих endpoint не изменялись.

Проверка после настройки локальной среды:
1. Выполнить `dotnet restore` и `dotnet build`.
2. Запустить PostgreSQL и API.
3. Авторизоваться пользователем с ролью `Admin`.
4. В Swagger вызвать оба endpoint `/api/lab10/...` и проверить JSON-ответы.
5. Проверить существующие операции заявок: создание, получение списка и записи, назначение инженера, смену статуса, ответы 404 для отсутствующих записей.
6. Для проверки сохранности данных создать заявку, перезапустить API и повторно получить её по идентификатору.

Фактические результаты выполнения тестов и применения миграций необходимо заполнить после запуска проекта в локальной среде; они не считаются выполненными только на основании подготовки исходного кода.
