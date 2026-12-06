# Отчёты по лабораторным работам

Здесь собраны пошаговые описания выполнения лабораторных работ 1–10:
постановка задачи, что реализовано, как запустить и как проверить результат.

| № | Тема | Проект | Отчёт |
|---|---|---|---|
| 1 | Обзор архитектур. Создание первого веб-приложения на ASP.NET Core | `HelloApp` | [lab-01.md](lab-01.md) |
| 2 | Разработка REST API на контроллерах ASP.NET Core Web API | `ProductApi` | [lab-02.md](lab-02.md) |
| 3 | Настройка маршрутизации и реализация middleware | `CustomerOrderApi` | [lab-03.md](lab-03.md) |
| 4 | Интеграция EF Core, миграции и CRUD в SQL Server | `CustomerOrderApi` | [lab-04.md](lab-04.md) |
| 5 | Identity и JWT-аутентификация | `CustomerOrderApi` | [lab-05.md](lab-05.md) |
| 6 | Swagger-документация и вызов внешнего API через HttpClient | `CustomerOrderApi` | [lab-06.md](lab-06.md) |
| 7 | Асинхронность и фоновый сервис BackgroundService | `CustomerOrderApi` | [lab-07.md](lab-07.md) |
| 8 | Чат на SignalR и WebSocket | `CustomerOrderApi` | [lab-08.md](lab-08.md) |
| 9 | Защита от CSRF, XSS, SQL-инъекций; Data Annotations и фильтры | `CustomerOrderApi` | [lab-09.md](lab-09.md) |
| 10 | Docker-контейнеризация и Docker Compose | `CustomerOrderApi` | [lab-10.md](lab-10.md) |

## Пошаговый сценарий выполнения

Если нужен не «что получилось», а «что делать по порядку» — смотрите
**[walkthrough.md](walkthrough.md)**: для ЛР 2–10 расписаны шаги, файлы, код,
команды и проверка на каждом этапе, а также таблицы частых ошибок.

## Общие требования к запуску

* .NET SDK 8.0 или новее (`dotnet --version`).
* SQL Server (Express/LocalDB/в контейнере) — для работ 4–10.
  Проще всего: `docker compose up -d sqlserver` из корня репозитория.
* Встроенный администратор: `admin@example.com` / `Admin123!`.

> Порт `CustomerOrderApi` — **5020** (HTTP) и **5021** (HTTPS) в профиле запуска.
> В Docker используется порт 8080 внутри контейнера, наружу публикуется `API_PORT`
> из `.env` (по умолчанию 5000).
