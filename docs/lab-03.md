# Лабораторная работа № 3

**Тема:** Настройка маршрутизации и реализация middleware-компонентов.

**Проект:** [`CustomerOrderApi`](../CustomerOrderApi)

---

## 1. Постановка задачи

1. Создать проект Web API для управления клиентами (`Customer`) и заказами (`Order`).
2. Настроить Endpoint Routing и атрибутную маршрутизацию.
3. Реализовать три собственных middleware: логирование, обработка ошибок,
   измерение времени выполнения запроса.
4. Создать `CustomersController` и `OrdersController` с CRUD-операциями,
   параметрами маршрутов и ограничениями.
5. Настроить корректные HTTP-статусы, JSON и валидацию.
6. Продемонстрировать порядок выполнения middleware и маршрутизации.

## 2. Модели

```csharp
public class Customer
{
    public int Id { get; set; }

    [Required, StringLength(100)]
    public string Name { get; set; } = string.Empty;

    [Required, EmailAddress, StringLength(150)]
    public string Email { get; set; } = string.Empty;

    [Phone, StringLength(30)]
    public string? Phone { get; set; }

    public ICollection<Order> Orders { get; set; } = new List<Order>();
}

public class Order
{
    public int Id { get; set; }
    [Range(1, int.MaxValue)] public int CustomerId { get; set; }
    public Customer? Customer { get; set; }
    [Required, StringLength(150)] public string Product { get; set; } = string.Empty;
    [Range(0.01, 100_000_000)] public decimal Amount { get; set; }
    public DateTime CreatedAt { get; set; }
}
```

## 3. Middleware-компоненты

### 3.1. Обработка ошибок — `ErrorHandlingMiddleware`

```csharp
public class ErrorHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ErrorHandlingMiddleware> _logger;
    private readonly IHostEnvironment _environment;

    public async Task Invoke(HttpContext context)
    {
        try { await _next(context); }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Необработанное исключение {Method} {Path}",
                context.Request.Method, context.Request.Path);

            context.Response.StatusCode = 500;
            context.Response.ContentType = "application/problem+json";

            await context.Response.WriteAsync(JsonSerializer.Serialize(new
            {
                title = "Произошла ошибка при обработке запроса",
                status = 500,
                // Подробности только в Development (ЛР № 9)
                detail = _environment.IsDevelopment() ? ex.Message : null,
                traceId = context.TraceIdentifier
            }));
        }
    }
}
```

### 3.2. Логирование — `LoggingMiddleware`

Пишет метод, путь и код ответа; query-строка очищается от потенциальных
секретов (`password`, `token`, …), чтобы несоответствовать требованиям ЛР № 9.

```csharp
_logger.LogInformation("[REQUEST] {Method} {Path}", context.Request.Method, safePath);
await _next(context);
_logger.LogInformation("[RESPONSE] {StatusCode}", context.Response.StatusCode);
```

### 3.3. Измерение времени — `TimingMiddleware`

```csharp
var watch = Stopwatch.StartNew();
try { await _next(context); }
finally
{
    watch.Stop();
    _logger.LogInformation("[TIMING] {Path} обработан за {ElapsedMs} мс",
        context.Request.Path, watch.ElapsedMilliseconds);

    if (!context.Response.HasStarted)
        context.Response.Headers["X-Processing-Time-Ms"] = watch.ElapsedMilliseconds.ToString();
}
```

## 4. Регистрация конвейера (`Program.cs`)

```csharp
// Ошибки — первыми, чтобы перехватить всё ниже по конвейеру
app.UseMiddleware<ErrorHandlingMiddleware>();
app.UseMiddleware<LoggingMiddleware>();
app.UseMiddleware<TimingMiddleware>();

app.UseStaticFiles();

app.UseRouting();          // маршрутизация
app.UseCors("Frontend");
app.UseRateLimiter();      // ЛР № 9 — после UseRouting (политики в метаданных endpoint)
app.UseAuthentication();   // ЛР № 5
app.UseAuthorization();
app.UseAntiforgery();      // ЛР № 9

app.MapControllers();
app.MapHub<ChatHub>("/chatHub");   // ЛР № 8

app.MapGet("/status", () => Results.Ok(new { status = "API is running", utc = DateTime.UtcNow }));
```

Важно: middleware, которым нужны данные маршрута, подключаются **после**
`UseRouting()`; `UseAuthentication` — перед `UseAuthorization`.

## 5. Контроллеры и маршруты

### Классы маршрутов

```csharp
[ApiController]
[Route("api/[controller]")]          // api/customers, api/orders
public class CustomersController : ControllerBase
{
    [HttpGet("{id:int:min(1)}")]     // ограничение: целое ≥ 1
    public async Task<IActionResult> GetById(int id) { ... }
}

[HttpGet("customer/{customerId:int:min(1)}")]   // api/orders/customer/1
public async Task<IActionResult> GetByCustomer(int customerId) { ... }
```

| Метод | Маршрут | Назначение |
|---|---|---|
| GET | `/api/customers?sortBy=name&desc=true` | список клиентов |
| GET | `/api/customers/1` | клиент с заказами |
| GET | `/api/customers/search?name=И` | безопасный поиск (ЛР № 9) |
| POST | `/api/customers` | создать клиента |
| PUT | `/api/customers/1` | обновить |
| DELETE | `/api/customers/1` | удалить (каскадно с заказами) |
| GET | `/api/orders?customerId=1&minAmount=100&page=1&pageSize=10` | фильтрация + пагинация |
| GET | `/api/orders/customer/1` | заказы клиента |
| POST | `/api/orders` | создать заказ |

Ограничения маршрутов вида `{id:int:min(1)}` не дают вызвать метод с
некорректным идентификатором — такой запрос вообще не сопоставится с
конечной точкой и вернёт `404`.

## 6. Запуск и проверка

```bash
dotnet run --project CustomerOrderApi
```

```bash
curl http://localhost:5020/status
# {"status":"API is running","utc":"..."}

curl http://localhost:5020/api/customers
curl http://localhost:5020/api/orders/customer/1

curl -X POST http://localhost:5020/api/customers \
     -H "Content-Type: application/json" \
     -d '{"name":"Сергей Новиков","email":"sergey@example.com","phone":"+375293333333"}'

curl -i http://localhost:5020/api/customers/0    # 404 — ограничение min(1)
```

В консоли видны строки всех middleware (порядок сверху вниз — от первого к
последнему, затем в обратном порядке при разворачивании стека):

```
info: [REQUEST] GET /api/customers
info: [TIMING] /api/customers обработан за 7 мс
info: [RESPONSE] 200 для GET /api/customers
```

Проверка обработки ошибок:

```bash
curl -i http://localhost:5020/api/diagnostics/throw
# HTTP/1.1 500, problem+json с title и traceId
```

## 7. Выводы

Порядок middleware определяет поведение приложения: обработчик ошибок стоит
первым, затем логирование и тайминг, и только после маршрутизации —
аутентификация и авторизация. Атрибутная маршрутизация с ограничениями
позволяет описать REST-ресурсы декларативно и отсечь некорректные URL ещё на
этапе сопоставления маршрута.
