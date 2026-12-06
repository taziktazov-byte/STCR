// ============================================================================
//  Лабораторная работа № 1
//  Тема: Обзор архитектур веб-приложений.
//        Создание первого веб-приложения на ASP.NET Core.
// ----------------------------------------------------------------------------
//  Минимальный проект (шаблон "Empty"/"Minimal API") демонстрирует:
//    • точку входа и конфигурацию приложения (WebApplication.CreateBuilder);
//    • построение приложения (builder.Build);
//    • регистрацию обработчиков маршрутов (MapGet/MapPost);
//    • запуск веб-сервера Kestrel (app.Run).
//
//  Запуск:
//     dotnet run --project HelloApp
//  Проверка в браузере:
//     https://localhost:5001/            -> Hello World!
//     https://localhost:5001/about       -> информация о приложении
//     https://localhost:5001/hello/Иван  -> приветствие по имени
//     https://localhost:5001/api/info    -> сведения о платформе
// ============================================================================

var builder = WebApplication.CreateBuilder(args);

// Если адреса не заданы профилем запуска, по умолчанию слушаем порт 5000.
// HTTPS в профиле «https» требует доверенного dev-сертификата (см. README).
if (string.IsNullOrEmpty(builder.Configuration["urls"]))
{
    builder.WebHost.UseUrls("http://localhost:5000");
}

var app = builder.Build();

// ---------------------------------------------------------------------------
// 1. Корневой маршрут — «Hello World!» (задание ЛР № 1)
// ---------------------------------------------------------------------------
app.MapGet("/", () => "Hello World!");

// ---------------------------------------------------------------------------
// 2. Новый пользовательский маршрут /about (задание ЛР № 1)
// ---------------------------------------------------------------------------
app.MapGet("/about", () => "Это моё первое веб-приложение на ASP.NET Core");

// ---------------------------------------------------------------------------
// 3. Дополнительные маршруты: параметры маршрута и данные в формате JSON
// ---------------------------------------------------------------------------
app.MapGet("/hello/{name}", (string name) =>
    $"Привет, {name}! Это ASP.NET Core Minimal API.");

app.MapGet("/api/info", (IServiceProvider services) => Results.Ok(new
{
    app = "HelloApp",
    lab = "Лабораторная работа № 1",
    framework = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
    os = System.Runtime.InteropServices.RuntimeInformation.OSDescription,
    environment = app.Environment.EnvironmentName,
    serverTimeUtc = DateTime.UtcNow,
    routes = new[] { "/", "/about", "/hello/{name}", "/api/info", "/api/echo" }
}));

// Обработчик POST-запроса: показывает, что приложение умеет принимать данные.
app.MapPost("/api/echo", (EchoRequest request) => Results.Ok(new
{
    received = request,
    message = $"Сервер получил текст: {request.Text}"
}));

// ---------------------------------------------------------------------------
// 4. Демонстрация жизненного цикла запроса (переход к ЛР № 2):
//    собственный middleware выполняется до и после обработчика.
// ---------------------------------------------------------------------------
app.Use(async (context, next) =>
{
    Console.WriteLine($"[MW] До следующего middleware: {context.Request.Method} {context.Request.Path}");
    await next.Invoke();
    Console.WriteLine($"[MW] После следующего middleware: {context.Response.StatusCode}");
});

app.Run();

/// <summary>Модель для POST-запроса /api/echo.</summary>
public record EchoRequest(string Text);
