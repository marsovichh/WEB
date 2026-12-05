# Отчет по ЛР8. REST: создание, чтение, назначение и статус

## Что сделано
1. Создан контроллер `TicketsController`, сервис `TicketService` и DTO для валидации.
2. Реализовано хранение заявок в памяти (через `List<Ticket>`).
3. Реализованы маршруты:
   - `POST /api/tickets` (201 Created)
   - `GET /api/tickets` (200 OK)
   - `GET /api/tickets/{id}` (200 OK, 404 Not Found)
   - `PATCH /api/tickets/{id}/assignee` (200 OK)
   - `PATCH /api/tickets/{id}/status` (200 OK, 409 Conflict)
4. Валидация входящих данных (400 Bad Request) через DataAnnotations.
5. Ошибки 500 не возвращают стектрейс клиенту. Настроено логирование.

## Скриншоты
![test1](e201.png)
![test2](e400.png)
![test3](e404.png)
![test4](e409.png)
![test5](success200.png)
![test6](e500.png)
*(Прикрепите скриншот Swagger с 201, 400, 409 и скриншот консоли с логом искусственной ошибки 500)*