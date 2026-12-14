// ============================================================================
//  Лабораторная работа № 2
//  Тема: Разработка REST API с использованием контроллеров ASP.NET Core Web API.
// ----------------------------------------------------------------------------
//  Демонстрируется:
//    • цепочка middleware (логирование запроса/ответа, «до/после»);
//    • маршрутизация: контроллеры (атрибутная) + минимальные API (MapGet);
//    • CRUD-контроллер ProductsController с пагинацией, фильтрацией, валидацией;
//    • корректные HTTP-статусы (200/201/204/400/404/500) и JSON-ответы;
//    • глобальная обработка ошибок (UseExceptionHandler + ProblemDetails);
//    • встроенное логирование запросов;
//    • Swagger для ручного тестирования API.
// ============================================================================

using System.Text.Json.Serialization;
using Microsoft.OpenApi.Models;
using ProductApi.Models;

var builder = WebApplication.CreateBuilder(args);

// ---------------------------------------------------------------------------
// Регистрация сервисов
// ---------------------------------------------------------------------------
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        // В JSON-ответах поля называются camelCase: id, name, price...
        options.JsonSerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
        options.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
    });
builder.Services.AddCors(options => options.AddPolicy("LabPanel", policy =>
    policy.WithOrigins("http://localhost:5020", "https://localhost:5021")
        .AllowAnyMethod().AllowAnyHeader()));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Product API",
        Version = "v1",
        Description = "REST API для управления товарами — лабораторная работа № 2",
        Contact = new OpenApiContact { Name = "Студент", Email = "student@example.com" }
    });
});
builder.Services.AddLogging();
builder.Services.AddProblemDetails();

var app = builder.Build();

// ---------------------------------------------------------------------------
// Логирование входящих запросов (встроенный ILogger)
// ---------------------------------------------------------------------------
var logger = app.Services.GetRequiredService<ILogger<Program>>();
app.Use(async (context, next) =>
{
    logger.LogInformation("Запрос: {Method} {Path}{Query}",
        context.Request.Method,
        context.Request.Path,
        context.Request.QueryString);
    await next();
});

// ---------------------------------------------------------------------------
// Глобальная обработка ошибок: клиенту не показывается стектрейс.
// AddProblemDetails() + UseExceptionHandler() возвращают RFC 7807 ProblemDetails.
// ---------------------------------------------------------------------------
app.UseExceptionHandler();

// ---------------------------------------------------------------------------
// Демонстрационный middleware «до/после» (как в методических указаниях)
// ---------------------------------------------------------------------------
app.Use(async (context, next) =>
{
    Console.WriteLine("До следующего middleware");
    await next.Invoke();
    Console.WriteLine("После следующего middleware");
});

// ---------------------------------------------------------------------------
// Swagger
// ---------------------------------------------------------------------------
app.UseCors("LabPanel");
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "Product API v1");
        options.RoutePrefix = "swagger";
    });
}

// ---------------------------------------------------------------------------
// Пользовательские минимальные маршруты
// ---------------------------------------------------------------------------
app.MapGet("/", () => "Hello from ASP.NET Core");
app.MapGet("/about", () => "Product API — лабораторная работа №2");
app.MapGet("/status", () => Results.Ok(new { status = "API is running", utc = DateTime.UtcNow }));

// Подключение контроллеров с CRUD (api/products)
app.MapControllers();

app.Run();
