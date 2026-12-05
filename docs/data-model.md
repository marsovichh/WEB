
# Модель данных

## 1. Основные сущности

### ServiceRequest — заявка на обслуживание

| Поле | Тип данных | Ключ | Описание |
|---|---|---|---|
| id | INT | PK | Идентификатор заявки |
| number | VARCHAR(50) | UNIQUE | Номер заявки |
| title | VARCHAR(80) | | Тема заявки |
| description | TEXT | | Описание |
| status | VARCHAR(20) | | Статус |
| type_id | SMALLINT | FK | Тип заявки |
| due_date | TIMESTAMPTZ | | Плановый срок |
| atm_id | INT | FK | Банкомат |
| created_by_user_id | INT | FK | Создатель |
| assignee_user_id | INT | FK | Исполнитель |
| created_at | TIMESTAMP | | Дата создания |

### RequestType — справочник типов заявок

| Поле | Тип данных | Ключ | Описание |
|---|---|---|---|
| id | SMALLINT | PK | Идентификатор типа |
| code | VARCHAR(30) | UNIQUE | Системный код |
| name | VARCHAR(100) | | Название |

Справочник содержит:

1. Scheduled — Плановое ТО.
2. Repair — Ремонт.
3. CashCollection — Инкассация.

### Atm — банкомат

| Поле | Тип данных | Ключ |
|---|---|---|
| id | INT | PK |
| number | VARCHAR(50) | UNIQUE |
| model | VARCHAR(100) | |
| address | TEXT | |
| zone_id | INT | FK |

### ServiceZone — участок обслуживания

| Поле | Тип данных | Ключ |
|---|---|---|
| id | INT | PK |
| name | VARCHAR(100) | |
| city | VARCHAR(100) | |

### User — пользователь

| Поле | Тип данных | Ключ |
|---|---|---|
| id | INT | PK |
| login | VARCHAR(50) | UNIQUE |
| full_name | VARCHAR(100) | |
| role | VARCHAR(20) | |

## 2. Связи сущностей

- ServiceZone 1:N Atm.
- Atm 1:N ServiceRequest.
- RequestType 1:N ServiceRequest.
- User 1:N ServiceRequest (создатель).
- User 1:N ServiceRequest (исполнитель).

## 3. Соответствие C# и SQL

| C# | API JSON | PostgreSQL |
|---|---|---|
| Id | id | id |
| Number | number | number |
| Title | title | title |
| Description | description | description |
| Status | status | status |
| Type | type | type_id → request_types.code |
| DueDate | dueDate | due_date |
| AtmId | atmId | atm_id |
| AssigneeUserId | assigneeUserId | assignee_user_id |
| CreatedAt | createdAt | created_at |

## 4. Особенности хранения данных

Тип заявки хранится в отдельном справочнике RequestType. В основной таблице ServiceRequest используется внешний ключ type_id.

Плановый срок выполнения хранится в поле due_date типа TIMESTAMPTZ. Поле допускает NULL, поскольку срок может быть не установлен.

Справочные данные вынесены в отдельные таблицы, что уменьшает дублирование и обеспечивает ссылочную целостность.

## 5. Итог

Структура базы данных предусматривает хранение заявок на обслуживание, типов заявок, пользователей, банкоматов и участков обслуживания.

Связи между сущностями реализованы посредством первичных и внешних ключей. Поля type_id и due_date обеспечивают согласование SQL-схемы с моделью приложения и API-контрактом.
