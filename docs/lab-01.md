# Лабораторная работа № 1

**Тема:** Обзор архитектур веб-приложений. Создание первого веб-приложения на ASP.NET Core.

**Проект:** [`HelloApp`](../HelloApp)

---

## 1. Постановка задачи

1. Установить .NET SDK (8.0 LTS) и познакомиться с IDE (Visual Studio 2022 / VS Code / Rider).
2. Создать проект ASP.NET Core (шаблон *Empty* / *Minimal API*).
3. Разобрать структуру проекта и назначение файлов.
4. Запустить приложение и увидеть ответ «Hello World!».
5. Добавить собственный маршрут `/about`.
6. Дополнительно: продемонстрировать параметры маршрута, приём данных POST и работу middleware.

## 2. Проверка окружения

```bash
dotnet --version
# 8.0.100 или новее
```

Ожидаемая структура проекта:

```
HelloApp/
├── HelloApp.csproj           # проект, зависимости, целевая платформа
├── Program.cs                # точка входа и конфигурация приложения
├── appsettings.json          # конфигурация (уровни логирования, AllowedHosts)
├── appsettings.Development.json
└── Properties/launchSettings.json  # профили запуска, адреса, переменные среды
```

## 3. Что реализовано

### Минимальный код запуска

```csharp
var builder = WebApplication.CreateBuilder(args);   // конфигуратор приложения
var app = builder.Build();                          // готовое приложение
app.MapGet("/", () => "Hello World!");              // обработчик GET /
app.Run();                                          // запуск Kestrel
```

### Маршруты приложения

| Метод | Маршрут | Результат |
|---|---|---|
| GET | `/` | `Hello World!` |
| GET | `/about` | `Это моё первое веб-приложение на ASP.NET Core` |
| GET | `/hello/{name}` | приветствие с параметром маршрута |
| GET | `/api/info` | JSON: среда, версия .NET, ОС, список маршрутов |
| POST | `/api/echo` | принимает JSON `{ "text": "..." }` и возвращает подтверждение |

Фрагменты кода (`Program.cs`):

```csharp
app.MapGet("/", () => "Hello World!");
app.MapGet("/about", () => "Это моё первое веб-приложение на ASP.NET Core");
app.MapGet("/hello/{name}", (string name) => $"Привет, {name}! Это ASP.NET Core Minimal API.");

app.MapPost("/api/echo", (EchoRequest request) => Results.Ok(new
{
    received = request,
    message = $"Сервер получил текст: {request.Text}"
}));
```

### Демонстрация жизненного цикла запроса

В конце конвейера добавлен собственный middleware, который выводит в консоль
сообщения **до** и **после** обработки запроса — это подготавливает к ЛР № 2–3:

```csharp
app.Use(async (context, next) =>
{
    Console.WriteLine($"[MW] До следующего middleware: {context.Request.Method} {context.Request.Path}");
    await next.Invoke();
    Console.WriteLine($"[MW] После следующего middleware: {context.Response.StatusCode}");
});
```

## 4. Запуск и проверка

```bash
dotnet run --project HelloApp
```

Приложение слушает `http://localhost:5000` (профиль `http` в `launchSettings.json`).

Проверка в браузере или через `curl`:

```bash
curl http://localhost:5000/                # Hello World!
curl http://localhost:5000/about           # Это моё первое веб-приложение на ASP.NET Core
curl http://localhost:5000/hello/Иван      # Привет, Иван! ...
curl http://localhost:5000/api/info        # JSON со сведениями о приложении
curl -X POST http://localhost:5000/api/echo \
     -H "Content-Type: application/json" \
     -d '{"text":"проверка"}'
```

В консоли при каждом запросе появляются строки `[MW] До следующего middleware ...`
и `[MW] После следующего middleware: 200` — видно, что запрос проходит через конвейер
в обе стороны.

## 5. Выводы

В ходе работы установлено, что ASP.NET Core — кроссплатформенный фреймворк с
модульной архитектурой: приложение собирается из конфигуратора
(`WebApplication.CreateBuilder`), конвейера middleware и набора конечных точек.
Минимальный проект требует одного файла `Program.cs`, а структура решения
(проект, конфигурация, профили запуска) обеспечивает удобную отладку и
развёртывание.
