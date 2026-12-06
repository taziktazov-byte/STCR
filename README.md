# Современные технологии серверной разработки — лабораторные работы 1–10

Репозиторий содержит выполненные лабораторные работы по методическим указаниям
«Современные технологии серверной разработки» (ПолесГУ, 2025) — от первого
веб-приложения на ASP.NET Core до контейнеризации в Docker Compose.

Весь код — **ASP.NET Core 8 (LTS)**, C# 12, решения на базе трёх проектов:

| Проект | Работы | Назначение |
|---|---|---|
| [`HelloApp`](HelloApp) | ЛР 1 | Первое приложение Minimal API: маршруты `/` и `/about` |
| [`ProductApi`](ProductApi) | ЛР 2 | REST API с контроллерами: CRUD, фильтрация, пагинация, логирование, Swagger |
| [`CustomerOrderApi`](CustomerOrderApi) | ЛР 3–10 | Сквозной проект: middleware, EF Core, Identity + JWT, Swagger + HttpClient, BackgroundService, SignalR-чат, защита, Docker |
| [`CustomerOrderApi.Tests`](CustomerOrderApi.Tests) | — | Тесты (xUnit): санитизация, JWT, валидация, кэш |

## Быстрый старт

```bash
# 1. Проверить SDK (нужен .NET 8 или новее)
dotnet --version

# 2. Восстановить зависимости и собрать решение
dotnet restore ModernServerDevelopment.sln
dotnet build ModernServerDevelopment.sln

# 3. Запустить конкретный проект
dotnet run --project HelloApp              # http://localhost:5000/about
dotnet run --project ProductApi            # http://localhost:5010/swagger
dotnet run --project CustomerOrderApi      # http://localhost:5020/swagger
```

> Для `CustomerOrderApi` нужен SQL Server (см. раздел «База данных»).
> Самый быстрый способ — `docker compose up --build` (порт 5000, Swagger на `/swagger`).

## Что сделано по каждой работе

| № | Тема | Где смотреть | Кратко |
|---|---|---|---|
| 1 | Обзор архитектур, первое веб-приложение | `HelloApp/Program.cs` | `WebApplication.CreateBuilder`, `MapGet("/")` → «Hello World!», `MapGet("/about")`, параметр маршрута `/hello/{name}`, POST `/api/echo`, собственный middleware «до/после» |
| 2 | REST API на контроллерах | `ProductApi/` | `ProductsController` с GET/POST/PUT/DELETE, фильтр по категории, поиск, сортировка, пагинация (`PagedResult<T>`), валидация, `CreatedAtAction`, `NoContent`, логирование запросов, `UseExceptionHandler` + ProblemDetails, Swagger |
| 3 | Маршрутизация и middleware | `CustomerOrderApi/Middleware/`, `Program.cs`, `Controllers/CustomersController.cs`, `OrdersController.cs` | `ErrorHandlingMiddleware`, `LoggingMiddleware`, `TimingMiddleware`, порядок `UseRouting → UseAuthentication → UseAuthorization → MapControllers`, ограничения маршрутов `{id:int:min(1)}`, `/status` |
| 4 | EF Core + SQL Server, миграции | `Data/AppDbContext.cs`, `Migrations/`, `Data/DatabaseMigrationService.cs` | DbContext, строка подключения, seeding (`HasData`), миграция `InitialCreate`, автоматическое применение миграций при старте, CRUD через `_context` |
| 5 | Identity + JWT | `Controllers/AuthController.cs`, `Services/TokenService.cs`, `Controllers/SecureController.cs`, `Data/IdentitySeeder.cs` | `IdentityDbContext`, регистрация/вход, выдача JWT, `[Authorize]`, `[Authorize(Roles = "Admin")]`, встроенный администратор `admin@example.com / Admin123!`, роли Admin/User |
| 6 | Swagger + HttpClient | `Program.cs` (SwaggerGen), `Services/CurrencyService.cs`, `Controllers/CurrencyController.cs` | Настройка `OpenApiInfo`, XML-комментарии, Bearer-авторизация в Swagger UI, `IHttpClientFactory` + `GetFromJsonAsync`, `/api/currency/USD` |
| 7 | Асинхронность + BackgroundService | `Services/CurrencyBackgroundService.cs`, `Services/CurrencyRatesCache.cs`, `Controllers/CachedCurrencyController.cs` | `async/await` на всём пути, `BackgroundService` с периодическим обновлением, `IMemoryCache`, `/api/cachedcurrency` |
| 8 | SignalR-чат | `Hubs/ChatHub.cs`, `wwwroot/chat.html`, `Services/ChatConnectionRegistry.cs`, `Controllers/ChatController.cs` | Общий чат, приват с админом, приват пользователю, комнаты (`JoinGroup/LeaveGroup/SendMessageToGroup`), история в БД, `[Authorize]` + `accessTokenFactory`, локальная копия клиента SignalR |
| 9 | Безопасность | `Middleware/ErrorHandlingMiddleware.cs`, `Filters/`, `Services/MessageSanitizer.cs`, `Controllers/CustomersController.cs` (`search`) | LINQ/параметризация против SQL-инъекций, санитизация против XSS, `AddAntiforgery`/`UseAntiforgery` + `[ValidateAntiForgeryToken]` для form-обработчиков, Data Annotations, глобальный фильтр валидации, `AttackDetectionFilter`, rate limiting (429), маскирование паролей в логах |
| 10 | Docker + Compose | `CustomerOrderApi/Dockerfile`, `docker-compose.yml`, `.dockerignore`, `.env.example` | Многоступенчатая сборка SDK → aspnet runtime, запуск от непривилегированного пользователя, SQL Server + API в одной сети, named volume, healthcheck, `.env`-переменные |

Подробный разбор каждой работы с командами и ожидаемыми результатами —
в каталоге [`docs/`](docs):

* [Лабораторная 1](docs/lab-01.md) · [2](docs/lab-02.md) · [3](docs/lab-03.md) · [4](docs/lab-04.md) · [5](docs/lab-05.md)
* [6](docs/lab-06.md) · [7](docs/lab-07.md) · [8](docs/lab-08.md) · [9](docs/lab-09.md) · [10](docs/lab-10.md)
* **[Пошаговый сценарий выполнения ЛР 2–10](docs/walkthrough.md)** — что делать по порядку, с кодом и проверкой

## База данных

Для локального запуска `CustomerOrderApi` на Windows со SQL Server Express
строка подключения по умолчанию (`appsettings.json`):

```
Server=.\SQLEXPRESS;Database=CustomerOrderDb;Trusted_Connection=True;TrustServerCertificate=True
```

Миграции применяются автоматически при старте (`DatabaseMigrationService`).
Вручную:

```bash
dotnet ef database update --project CustomerOrderApi
```

Для другого SQL Server задайте строку подключения через переменную окружения:

```bash
export ConnectionStrings__DefaultConnection="Server=localhost,1433;Database=CustomerOrderDb;User Id=sa;Password=YourStrong!Passw0rd;TrustServerCertificate=True;Encrypt=False"
dotnet run --project CustomerOrderApi
```

## Запуск в Docker (ЛР 10)

```bash
cp .env.example .env     # при необходимости измените пароли
docker compose up --build
```

* API: <http://localhost:5000/swagger>
* Чат: <http://localhost:5000/chat.html>
* Health: <http://localhost:5000/health>
* Данные SQL Server сохраняются в томе `sqlserver-data`.

## Тесты

```bash
dotnet test CustomerOrderApi.Tests/CustomerOrderApi.Tests.csproj
```

Покрыто: санитизация XSS/HTML, детектор подозрительного ввода, генерация и
проверка JWT, Data Annotations моделей, кэш курсов валют.

## Учётные записи и адреса

| Что | Значение |
|---|---|
| Администратор | `admin@example.com` / `Admin123!` |
| Роль нового пользователя | `User` |
| Swagger (dev) | `/swagger` |
| Хаб чата | `/chatHub` |
| Клиент чата | `/chat.html` |
| Health-check | `/health` |

## Структура репозитория

```
.
├── HelloApp/                     # ЛР 1
├── ProductApi/                   # ЛР 2
├── CustomerOrderApi/             # ЛР 3–10
│   ├── Configuration/            # JwtOptions
│   ├── Controllers/              # Customers, Orders, Auth, Secure, Currency, CachedCurrency, Chat, Diagnostics
│   ├── Data/                     # AppDbContext, IdentitySeeder, миграции-сервис, health-check
│   ├── Filters/                  # ValidateModel, AttackDetection
│   ├── Hubs/                     # ChatHub
│   ├── Middleware/               # ErrorHandling, Logging, Timing
│   ├── Migrations/               # InitialCreate + модель
│   ├── Services/                 # JWT, валюты, кэш, фоновый сервис, санитизация, реестр чата
│   ├── wwwroot/                  # chat.html + signalr.min.js
│   ├── Dockerfile
│   └── Program.cs
├── CustomerOrderApi.Tests/       # xUnit-тесты
├── docs/                         # отчёты по лабораторным работам
├── docker-compose.yml
├── .env.example
└── ModernServerDevelopment.sln
```

## Примечания по версиям пакетов

* `Microsoft.EntityFrameworkCore.SqlServer`, `Microsoft.EntityFrameworkCore.Design`,
  `Microsoft.AspNetCore.Identity.EntityFrameworkCore`,
  `Microsoft.AspNetCore.Authentication.JwtBearer` — **8.0.8**.
* `Swashbuckle.AspNetCore` — **6.9.0**.
* Пакет `System.IdentityModel.Tokens.Jwt` отдельно устанавливать не требуется:
  он приходит транзитивно с `JwtBearer`, классы `JwtSecurityTokenHandler` доступны.
* Обратите внимание: физические файлы `.env` в репозитории нет (добавлен в
  `.gitignore`), используйте `.env.example`.

---

**Автор:** учебный проект по дисциплине «Современные технологии серверной разработки».
