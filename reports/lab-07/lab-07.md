# Отчет по ЛР7. ASP.NET Core: каркас Web API

## Что сделано
1. Создан проект ASP.NET Core Web API в папке `/backend` (рядом с `/frontend`).
2. Зафиксирован HTTP-порт 5000 в `launchSettings.json`.
3. Настроен Swagger (доступен в режиме Development).
4. Созданы папки `Controllers`, `Services`, `Models`, `Data`.
5. Написан сервис `AppInfoService` и зарегистрирован через DI в `Program.cs`.
6. Добавлены служебные эндпоинты `GET /health` и `GET /info`.
7. Исключены папки `bin/` и `obj/` из Git.

## Чеклист /health ≠ создание
| Утверждение | да/нет |
|---|---|
| /health возвращает 200 без тела заявки | да |
| /health не принимает title, siteId, description | да |
| Успешный /health не доказывает работу POST | да |
| Создание главного объекта относится к ЛР8 | да |
| README прямо объясняет это различие | да |
| Swagger и /health проверены отдельно | да |

## Скриншоты
![health](health.png)
![info](info.png)