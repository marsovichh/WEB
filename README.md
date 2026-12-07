# Цифровой сервис управления заявками на техническое обслуживание и ремонт сети банкоматов

**Тема проекта:** Проектирование цифровой экосистемы предприятия АО «Райффайзенбанк» и разработка программного обеспечения «Цифровой сервис управления заявками на техническое обслуживание и ремонт сети банкоматов».

Учебный проект для автоматизации регистрации и обработки заявок на обслуживание банкоматов, назначения инженеров, контроля статусов и оптимизации последовательности посещения объектов. Проект не является интеграцией с внутренними системами АО «Райффайзенбанк».

## Стек и версии

- Frontend: Vue 3, Vite 8, Node.js 22.18+ или 24.11+.
- Backend: ASP.NET Core Web API, .NET 8.
- Данные: PostgreSQL 14+, Npgsql 8, Entity Framework Core 8.
- Авторизация: JWT, роли `Admin` и `Engineer`, BCrypt для паролей.
- Карта: Leaflet/OpenStreetMap; маршрут — расчётная последовательность посещения, не дорожная навигация.

## Структура репозитория

```text
WEB/
├── README.md
├── .gitignore
├── frontend/
│   ├── .env.example
│   └── src/
├── backend/
│   ├── Migrations/
│   ├── Controllers/
│   ├── Services/
│   └── Program.cs
├── db/
│   ├── schema.sql
│   ├── seed.sql
│   └── queries.sql
└── docs/
    ├── acceptance-check.md
    ├── known-defects.md
    ├── predefense-check.md
    ├── kursovaya-zapisка.md
    └── reports/
        ├── lab-12.md
        └── lab-13.md
```

## Требования

- .NET 8 SDK.
- Node.js 22.18+ или 24.11+.
- PostgreSQL 14+ и доступ к локальному серверу БД.

## Подготовка базы данных

Для **новой пустой учебной базы** создайте `course_atm`, затем выполните в pgAdmin Query Tool:

1. `db/schema.sql` — создание актуальной структуры.
2. `db/seed.sql` — справочники типов заявок и неисправностей. Скрипт рассчитан на повторный запуск.

Для **уже существующей базы проекта** не удаляйте таблицы и не запускайте повторно миграции переноса данных. Сначала сделайте резервную копию и проверьте историю EF Core:

```sql
SELECT * FROM "__EFMigrationsHistory" ORDER BY "MigrationId";
```

В проекте находится миграция `20261205221220_InitialCreate`. Если она уже присутствует в `__EFMigrationsHistory`, повторно применять её не требуется. Если база существующая, но история миграций отсутствует, не запускайте `dotnet ef database update` вслепую: сначала нужно сопоставить фактическую схему с миграцией. SQL-файлы в `db/migrations/` — отдельные миграции прежней схемы; выполнять их следует только по соответствующему сценарию перехода и один раз.

## Настройка секретов backend

Строку подключения и JWT-ключ не храните в Git. Из папки `backend` выполните:

```powershell
dotnet user-secrets init
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=course_atm;Username=postgres;Password=ВАШ_ПАРОЛЬ"
dotnet user-secrets set "Jwt:Key" "ЗАМЕНИТЕ_СЛУЧАЙНЫМ_СЕКРЕТОМ_НЕ_КОРОЧЕ_32_БАЙТ"
```

Если в базе ещё нет активного администратора с хэшем пароля, задайте пароль первичного администратора:

```powershell
dotnet user-secrets set "BootstrapAdmin:Login" "admin"
dotnet user-secrets set "BootstrapAdmin:Password" "ВАШ_УЧЕБНЫЙ_ПАРОЛЬ"
dotnet user-secrets set "BootstrapAdmin:FullName" "Системный администратор"
```

При уже существующем активном администраторе bootstrap не перезаписывает его пароль. Используйте фактическую учётную запись из вашей БД. Не помещайте пароли в отчёт, публичный README или скриншоты.

## Запуск backend (порт 5000)

Терминал №1:

```powershell
cd backend
dotnet restore
dotnet build
dotnet run --launch-profile http
```

- API: `http://localhost:5000`.
- Swagger: `http://localhost:5000/swagger`.
- Проверка API: `http://localhost:5000/health`.
- Проверка PostgreSQL: `http://localhost:5000/health/database`.

## Запуск frontend (порт 5173)

Скопируйте `frontend/.env.example` в `frontend/.env.local` и проверьте значения:

```dotenv
VITE_USE_MOCK=false
VITE_API_BASE_URL=http://localhost:5000
```

Терминал №2:

```powershell
cd frontend
npm ci
npm run dev
```

Откройте `http://localhost:5173`. После изменения `.env.local` перезапустите Vite. При `VITE_USE_MOCK=false` данные загружаются из API, а не из mock-модуля. `VITE_API_BASE_URL` направляет запросы браузера непосредственно на порт 5000; CORS backend разрешает origin `http://localhost:5173` и `http://127.0.0.1:5173`.

## Роли и обязательный сценарий

1. Администратор входит в систему.
2. Администратор создаёт заявку на обслуживание существующего активного банкомата.
3. Администратор назначает заявку активному инженеру.
4. Инженер входит под собственной учётной записью.
5. Инженер открывает назначенную ему заявку и переводит её в `InProgress`.
6. ID и номер заявки сверяются в интерфейсе, Network и PostgreSQL.
7. Backend перезапускается; повторный GET подтверждает сохранность той же записи.

Подробный протокол проверки: `docs/acceptance-check.md`. SQL для проверки: `db/queries.sql`.

## API, таблицы и проверочные запросы

Основные маршруты:

- `POST /api/auth/login` — вход.
- `POST /api/tickets` — создание заявки (Admin, ответ `201 Created`).
- `PATCH /api/tickets/{id}/assignee` — назначение инженера (Admin).
- `PATCH /api/tickets/{id}/status` — изменение статуса назначенной заявки (Engineer).
- `GET /api/tickets/{id}` — получение заявки с учётом роли.

Заявки хранятся в PostgreSQL в таблице `service_requests` (не `tickets`). Банкоматы — `atms`, пользователи — `users`. Поля для сверки: `id`, `number`, `title`, `status`, `assignee_user_id`.

## Документация лабораторных работ 12–13

- `docs/acceptance-check.md` — сквозная приёмка, включая проверку доступа и сохранности.
- `docs/known-defects.md` — карточки исправленных дефектов и известные ограничения.
- `docs/predefense-check.md` — контрольный список предзащиты и сценарий демонстрации на 7 минут.
- `docs/kursovaya-zapisка.md` — шаблон структуры пояснительной записки.
- `docs/reports/lab-12.md` — отчёт по сквозной сборке.
- `docs/reports/lab-13.md` — отчёт по предзащите с местами для фактических результатов и скриншотов.

## Git и безопасность

Не добавляйте в репозиторий `.env`, `.env.local`, `appsettings.Development.json`, `appsettings.Local.json`, `node_modules`, `bin`, `obj`, `dist`, секреты, дампы и резервные копии БД. Для демонстрации истории изменений публикуйте коммиты и ссылку на Git-репозиторий; ZIP-архив исходников не заменяет историю Git.

## Известные ограничения

- Маршрут рассчитывает порядок посещения объектов по координатам и параметрам заявок; это не полноценная дорожная навигация с пробками.
- Координаты банкоматов нужно проверять на карте.
- Проект является учебным и не подключён к закрытым внутренним сервисам банка.
