# Пошаговый разбор лабораторных работ 2–10

Этот документ — «сценарий выполнения»: что делать по порядку, какие файлы
создавать, какой код писать, почему именно так и как проверить результат.
В отличие от отчётов `lab-XX.md` (где разложено «что получилось»), здесь всё
идёт в том порядке, в котором работы реально выполняются.

> ЛР 1 разобрана в [lab-01.md](lab-01.md) — там отдельный проект `HelloApp`.
> ЛР 3–10 — это один нарастающий проект `CustomerOrderApi`: каждая следующая
> работа добавляет слой к предыдущей.

---

## 0. Общая картина

| Проект | Работы | Порт | Что это |
|---|---|---|---|
| `HelloApp` | ЛР 1 | 5000 | Minimal API, первый запуск |
| `ProductApi` | ЛР 2 | 5010/5011 | REST API на контроллерах, данные в памяти |
| `CustomerOrderApi` | ЛР 3–10 | 5020/5021 | Сквозной проект: middleware → EF Core → JWT → Swagger → фоновые сервисы → SignalR → безопасность → Docker |
| `CustomerOrderApi.Tests` | ЛР 5, 7, 9 | — | xUnit-тесты (JWT, кэш, валидация, санитизация) |

Логика наращивания `CustomerOrderApi`:

```
ЛР3  маршруты + 3 middleware           (данные пока в памяти)
ЛР4  + EF Core, БД, миграции           (контроллеры переходят на DbContext)
ЛР5  + Identity, JWT, роли             (контекст → IdentityDbContext)
ЛР6  + Swagger (уже был) и HttpClient  (курсы валют)
ЛР7  + BackgroundService и кэш         (курсы обновляются сами)
ЛР8  + SignalR-чат и история в БД
ЛР9  + защита: SQLi/XSS/CSRF/rate limit/фильтры
ЛР10 + Dockerfile и docker compose
```

### Подготовка окружения (один раз)

```bash
# 1. SDK и инструменты
dotnet --version                 # нужен 8.0.x или новее
dotnet tool install --global dotnet-ef   # для миграций (ЛР4)

# 2. Сборка всего решения
dotnet restore ModernServerDevelopment.sln
dotnet build ModernServerDevelopment.sln

# 3. SQL Server — проще всего контейнером (нужен для ЛР4–10)
docker compose up -d sqlserver
# либо локальный SQL Server Express с именованным экземпляром .\SQLEXPRESS
```

Если SQL Server локальный (Windows, SQL Express), строка подключения в
`appsettings.json` уже настроена:

```
Server=.\SQLEXPRESS;Database=CustomerOrderDb;Trusted_Connection=True;TrustServerCertificate=True
```

Если SQL Server в Docker — переопределите строку подключения переменной
окружения (двойное подчёркивание = вложенный ключ):

```bash
export ConnectionStrings__DefaultConnection="Server=localhost,1433;Database=CustomerOrderDb;User Id=sa;Password=YourStrong!Passw0rd;TrustServerCertificate=True;Encrypt=False"
```

### Как проверять запросы

Все примеры ниже — `curl`. В PowerShell то же самое делает `curl.exe`
(не алиас `Invoke-WebRequest`). Удобно и через `.http`-файл
`CustomerOrderApi/CustomerOrderApi.http` в Visual Studio / VS Code (REST Client).

---

## 1. Лабораторная работа № 2 — REST API на контроллерах (`ProductApi`)

**Цель:** сделать полноценный CRUD-сервис товаров с пагинацией, фильтрацией,
сортировкой, корректными HTTP-статусами, логированием и Swagger. Данные — в
памяти, база пока не нужна.

**Результат:** `GET/POST/PUT/DELETE /api/products`, страница товаров в
`PagedResult<T>`, 400/404/201/204, Swagger на `http://localhost:5010/swagger`.

### Шаг 1. Создать проект

```bash
dotnet new webapi -n ProductApi
dotnet sln ModernServerDevelopment.sln add ProductApi/ProductApi.csproj
dotnet add ProductApi package Swashbuckle.AspNetCore --version 6.9.0
```

Шаблон создаёт `WeatherForecast`-пример — его удаляют. В `Program.cs`
остаётся только «скелет» `builder` → `app`.

**Почему отдельный проект:** ЛР 2 — про контроллеры и REST, а `HelloApp`
(ЛР 1) намеренно остаётся минимальным, чтобы было видно разницу между
Minimal API и контроллерами.

### Шаг 2. Задать порты

`ProductApi/Properties/launchSettings.json`: профиль `http` →
`http://localhost:5010`, профиль `https` → `https://localhost:5011`.
Разные порты у трёх проектов нужны, чтобы они могли работать одновременно.

### Шаг 3. Модель товара

`ProductApi/Models/Product.cs`:

```csharp
public class Product
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Имя товара обязательно")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Имя должно содержать от 2 до 100 символов")]
    public string Name { get; set; } = string.Empty;

    [Range(0.01, 1_000_000, ErrorMessage = "Цена должна быть в диапазоне от 0.01 до 1 000 000")]
    public decimal Price { get; set; }

    [Required(ErrorMessage = "Категория обязательна")]
    [StringLength(50)]
    public string Category { get; set; } = string.Empty;
}
```

Data Annotations здесь — не «для красоты»: с `[ApiController]` ASP.NET Core
сам проверяет модель и возвращает 400 с описанием ошибок.

### Шаг 4. Контейнер страницы

`ProductApi/Models/PagedResult.cs` — универсальный ответ для любых списков:

```csharp
public record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
    public bool HasNextPage => Page < TotalPages;
}
```

Клиенту не нужно самому считать страницы — `totalPages` и `hasNextPage`
приходят в JSON.

### Шаг 5. Хранилище в памяти

В контроллере — статический список из 6 товаров и объект-замок:

```csharp
private static readonly List<Product> Products = new()
{
    new Product { Id = 1, Name = "Laptop",     Price = 1500, Category = "Electronics" },
    new Product { Id = 2, Name = "Mouse",      Price = 25,   Category = "Accessories" },
    new Product { Id = 3, Name = "Keyboard",   Price = 45,   Category = "Accessories" },
    new Product { Id = 4, Name = "Monitor",    Price = 300,  Category = "Electronics" },
    new Product { Id = 5, Name = "Headphones", Price = 120,  Category = "Audio" },
    new Product { Id = 6, Name = "Webcam",     Price = 80,   Category = "Accessories" }
};

private static readonly object SyncRoot = new();
```

`List<T>` не потокобезопасен: два одновременных POST могут получить один и тот
же `Id`. Поэтому изменение списка — внутри `lock (SyncRoot)`. В ЛР 4 эту роль
возьмёт на себя база данных.

### Шаг 6. Атрибуты контроллера

```csharp
[ApiController]
[Route("api/[controller]")]        // → api/products
[Produces("application/json")]
public class ProductsController : ControllerBase
```

* `[ApiController]` — автоматическая валидация модели, автоматический 400,
  «умная» привязка параметров;
* `[Route("api/[controller]")]` — токен `[controller]` = имя класса без
  суффикса `Controller`;
* `Produces` — контроллер всегда отдаёт JSON.

### Шаг 7. Список с пагинацией, фильтрами и сортировкой

```csharp
[HttpGet]
public ActionResult<PagedResult<Product>> GetAll(
    int page = 1,
    int pageSize = 2,
    string? category = null,
    string? search = null,
    string sortBy = "name",
    bool desc = false)
{
    if (page < 1 || pageSize < 1 || pageSize > 50)
        return BadRequest("Параметры пагинации некорректны: page >= 1, 1 <= pageSize <= 50.");

    var query = Products.AsEnumerable();

    if (!string.IsNullOrWhiteSpace(category))
        query = query.Where(p => p.Category.Equals(category, StringComparison.OrdinalIgnoreCase));

    if (!string.IsNullOrWhiteSpace(search))
        query = query.Where(p => p.Name.Contains(search, StringComparison.OrdinalIgnoreCase));

    query = sortBy.ToLowerInvariant() switch
    {
        "price" => desc ? query.OrderByDescending(p => p.Price) : query.OrderBy(p => p.Price),
        _       => desc ? query.OrderByDescending(p => p.Name)  : query.OrderBy(p => p.Name)
    };

    var filtered = query.ToList();
    var items = filtered.Skip((page - 1) * pageSize).Take(pageSize).ToList();

    return Ok(new PagedResult<Product>(items, page, pageSize, filtered.Count));
}
```

Порядок важен: **фильтр → сортировка → пагинация**. Если пагинировать до
фильтра, `totalCount` будет неверным.

### Шаг 8. Получение по Id и по категории

```csharp
[HttpGet("{id:int:min(1)}")]
public ActionResult<Product> GetById([FromRoute] int id)
{
    var product = Products.FirstOrDefault(p => p.Id == id);
    if (product is null)
    {
        _logger.LogWarning("Товар с Id={Id} не найден", id);
        return NotFound(new { message = $"Товар с Id={id} не найден" });
    }
    return Ok(product);
}

[HttpGet("category/{name}")]
public ActionResult<IEnumerable<Product>> GetByCategory([FromRoute] string name)
{
    var items = Products
        .Where(p => p.Category.Equals(name, StringComparison.OrdinalIgnoreCase))
        .ToList();

    return items.Count == 0
        ? NotFound(new { message = $"В категории «{name}» нет товаров" })
        : Ok(items);
}
```

`{id:int:min(1)}` — ограничения маршрута: `api/products/abc` и
`api/products/0` до метода вообще не дойдут (404 от маршрутизации), а
`api/products/999` дойдёт и вернёт 404 уже из кода.

### Шаг 9. Создание (201 + Location)

```csharp
[HttpPost]
public ActionResult<Product> Create([FromBody] Product product)
{
    if (string.IsNullOrWhiteSpace(product.Name) || product.Price <= 0
        || string.IsNullOrWhiteSpace(product.Category))
        return BadRequest("Неверные данные для создания товара.");

    lock (SyncRoot)
    {
        product.Id = Products.Count == 0 ? 1 : Products.Max(p => p.Id) + 1;
        Products.Add(product);
    }

    return CreatedAtAction(nameof(GetById), new { id = product.Id }, product);
}
```

`CreatedAtAction` — это и статус 201, и заголовок
`Location: http://localhost:5010/api/products/7`: клиент сразу получает адрес
созданного ресурса.

### Шаг 10. Обновление и удаление (204)

```csharp
[HttpPut("{id:int}")]
public IActionResult Update([FromRoute] int id, [FromBody] Product updatedProduct)
{
    var product = Products.FirstOrDefault(p => p.Id == id);
    if (product is null) return NotFound(new { message = $"Товар с Id={id} не найден" });

    if (string.IsNullOrWhiteSpace(updatedProduct.Name) || updatedProduct.Price <= 0
        || string.IsNullOrWhiteSpace(updatedProduct.Category))
        return BadRequest("Неверные данные для обновления товара.");

    product.Name = updatedProduct.Name;
    product.Price = updatedProduct.Price;
    product.Category = updatedProduct.Category;
    return NoContent();          // 204
}

[HttpDelete("{id:int}")]
public IActionResult Delete([FromRoute] int id)
{
    var product = Products.FirstOrDefault(p => p.Id == id);
    if (product is null) return NotFound(new { message = $"Товар с Id={id} не найден" });

    Products.Remove(product);
    return NoContent();          // 204
}
```

`204 No Content` — правильный ответ на успешное изменение/удаление, когда тело
не нужно.

### Шаг 11. Собрать `Program.cs`

```csharp
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
    });

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options => options.SwaggerDoc("v1", new OpenApiInfo
{
    Title = "Product API", Version = "v1",
    Description = "REST API для управления товарами — лабораторная работа № 2"
}));
builder.Services.AddProblemDetails();      // RFC 7807 для ошибок

var app = builder.Build();

// 1) логирование запросов
var logger = app.Services.GetRequiredService<ILogger<Program>>();
app.Use(async (context, next) =>
{
    logger.LogInformation("Запрос: {Method} {Path}{Query}",
        context.Request.Method, context.Request.Path, context.Request.QueryString);
    await next();
});

// 2) глобальная обработка ошибок: клиент не видит стектрейс
app.UseExceptionHandler();

// 3) демонстрационный middleware «до/после»
app.Use(async (context, next) =>
{
    Console.WriteLine("До следующего middleware");
    await next.Invoke();
    Console.WriteLine("После следующего middleware");
});

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "Product API v1");
        options.RoutePrefix = "swagger";
    });
}

app.MapGet("/", () => "Hello from ASP.NET Core");
app.MapGet("/about", () => "Product API — лабораторная работа №2");
app.MapGet("/status", () => Results.Ok(new { status = "API is running", utc = DateTime.UtcNow }));
app.MapControllers();
app.Run();
```

Порядок middleware: **ошибки → логирование → всё остальное**. Если обработчик
ошибок поставить после логирования, исключение из логирования уже не поймается.

### Шаг 12. Проверка

```bash
dotnet run --project ProductApi
```

```bash
# пагинация: 2 первых товара по алфавиту
curl "http://localhost:5010/api/products?page=1&pageSize=2"

# фильтр + поиск + сортировка по цене
curl "http://localhost:5010/api/products?category=Accessories&search=key&sortBy=price&desc=true"

# товар по Id и несуществующий
curl -i http://localhost:5010/api/products/1
curl -i http://localhost:5010/api/products/999        # 404

# категория
curl "http://localhost:5010/api/products/category/Audio"

# неверная пагинация
curl -i "http://localhost:5010/api/products?pageSize=100"   # 400

# создание: 201 + Location
curl -i -X POST http://localhost:5010/api/products \
     -H "Content-Type: application/json" \
     -d '{"name":"Tablet","price":600,"category":"Electronics"}'

# некорректные данные: 400 от Data Annotations
curl -i -X POST http://localhost:5010/api/products \
     -H "Content-Type: application/json" \
     -d '{"name":"X","price":-5,"category":""}'

# обновление и удаление: 204
curl -i -X PUT http://localhost:5010/api/products/7 \
     -H "Content-Type: application/json" \
     -d '{"name":"Tablet Pro","price":700,"category":"Electronics"}'
curl -i -X DELETE http://localhost:5010/api/products/7
```

Swagger: <http://localhost:5010/swagger> — все маршруты видны и вызываются
из браузера (для ЛР 2 авторизация ещё не нужна).

### Частые ошибки ЛР 2

| Симптом | Причина |
|---|---|
| `api/products` → 404 | не вызван `app.MapControllers()` |
| 400 без тела при POST | `[ApiController]` + невалидная модель; смотрите `errors` в ProblemDetails |
| `CreatedAtAction` падает 500 | имя действия не совпадает с методом `GetById` или маршрут не строится |
| В JSON `PascalCase` | не настроен `PropertyNamingPolicy = CamelCase` |
| `lock` не помогает | блокируется только запись, но чтение идёт по живому списку — для учебного примера это допустимо, в ЛР 4 решается СУБД |

---

## 2. Лабораторная работа № 3 — маршрутизация и middleware (`CustomerOrderApi`)

**Цель:** создать сквозной проект `CustomerOrderApi`, разобраться с
маршрутизацией (атрибуты, ограничения, вложенные маршруты) и тремя
собственными middleware: обработка ошибок, логирование, тайминг.

**Результат:** конвейер `Error → Logging → Timing → ... → контроллеры`,
маршруты `api/customers`, `api/customers/{id:int:min(1)}`,
`api/orders/customer/{id}`, `/status`, заголовок `X-Processing-Time-Ms`,
безопасный JSON на 500.

> **Важно про хранилище.** В методичке на ЛР 3 данные лежат в
> `static List<...>` прямо в контроллере. В нашем репозитории контроллеры
> сразу работают через EF Core (`AppDbContext`) — потому что проект
> нарастающий, и в ЛР 4 всё равно пришлось бы переписывать. Ниже показан
> «учебный» вариант с `List`, а в скобках — что стоит в итоговом коде.

### Шаг 1. Создать проект и задать порты

```bash
dotnet new webapi -n CustomerOrderApi
dotnet sln ModernServerDevelopment.sln add CustomerOrderApi/CustomerOrderApi.csproj
dotnet add CustomerOrderApi package Swashbuckle.AspNetCore --version 6.9.0
```

`launchSettings.json`: `http` → `http://localhost:5020`, `https` →
`https://localhost:5021`.

### Шаг 2. Модели

`Models/Customer.cs` и `Models/Order.cs` — с Data Annotations и навигацией:

```csharp
public class Customer
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Имя обязательно")]
    [StringLength(100, ErrorMessage = "Имя не должно превышать 100 символов")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "Email обязателен")]
    [EmailAddress(ErrorMessage = "Некорректный email")]
    [StringLength(150)]
    public string Email { get; set; } = string.Empty;

    [Phone(ErrorMessage = "Некорректный номер телефона")]
    [StringLength(30)]
    public string? Phone { get; set; }

    public ICollection<Order> Orders { get; set; } = new List<Order>();
}

public class Order
{
    public int Id { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Идентификатор клиента должен быть положительным")]
    public int CustomerId { get; set; }

    [ForeignKey(nameof(CustomerId))]
    public Customer? Customer { get; set; }

    [Required(ErrorMessage = "Название товара обязательно")]
    [StringLength(150)]
    public string Product { get; set; } = string.Empty;

    [Range(0.01, 100_000_000, ErrorMessage = "Сумма заказа должна быть положительной")]
    public decimal Amount { get; set; }

    public DateTime CreatedAt { get; set; }
}
```

Связь «клиент → много заказов» понадобится в ЛР 4 (`Include`).

### Шаг 3. Middleware обработки ошибок

`Middleware/ErrorHandlingMiddleware.cs` — самый внешний слой:

```csharp
public class ErrorHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ErrorHandlingMiddleware> _logger;
    private readonly IHostEnvironment _environment;

    public ErrorHandlingMiddleware(RequestDelegate next,
        ILogger<ErrorHandlingMiddleware> logger, IHostEnvironment environment)
    {
        _next = next; _logger = logger; _environment = environment;
    }

    public async Task Invoke(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Необработанное исключение при обработке {Method} {Path}",
                context.Request.Method, context.Request.Path);

            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            context.Response.ContentType = "application/problem+json";

            var problem = new
            {
                type = "https://tools.ietf.org/html/rfc7231#section-6.6.1",
                title = "Произошла ошибка при обработке запроса",
                status = 500,
                // detail — только в Development (ЛР 9: не светить внутренности)
                detail = _environment.IsDevelopment() ? ex.Message : null,
                traceId = context.TraceIdentifier
            };

            await context.Response.WriteAsync(JsonSerializer.Serialize(problem));
        }
    }
}
```

Классический `try/catch` вокруг `await _next(context)` — так ловятся
исключения **всех** внутренних middleware и контроллеров. В ЛР 9 эту же задачу
будет решать встроенный `UseExceptionHandler()` + `AddProblemDetails()`, но
свой middleware остаётся как учебный пример.

### Шаг 4. Middleware логирования

`Middleware/LoggingMiddleware.cs`:

```csharp
public async Task Invoke(HttpContext context)
{
    var safePath = SanitizePath(context.Request.Path, context.Request.QueryString);
    _logger.LogInformation("[REQUEST] {Method} {Path}", context.Request.Method, safePath);

    await _next(context);

    _logger.LogInformation("[RESPONSE] {StatusCode} для {Method} {Path}",
        context.Response.StatusCode, context.Request.Method, safePath);
}

private static string SanitizePath(PathString path, QueryString query)
{
    if (!query.HasValue) return path.Value ?? "/";

    string[] sensitive = { "password", "token", "secret", "apikey", "api_key" };
    var pairs = query.Value!.TrimStart('?')
        .Split('&', StringSplitOptions.RemoveEmptyEntries)
        .Select(pair =>
        {
            var parts = pair.Split('=', 2);
            var key = Uri.UnescapeDataString(parts[0]);
            return sensitive.Any(s => key.Contains(s, StringComparison.OrdinalIgnoreCase))
                ? $"{key}=***"
                : pair;
        });

    return $"{path}?{string.Join('&', pairs)}";
}
```

Зачем маскировать query: токены и пароли в query-строке попадают в логи, а
логи — в общий доступ. Это требование ЛР 9, но заложено сразу.

### Шаг 5. Middleware тайминга

`Middleware/TimingMiddleware.cs`:

```csharp
public async Task Invoke(HttpContext context)
{
    var watch = Stopwatch.StartNew();
    try
    {
        await _next(context);
    }
    finally
    {
        watch.Stop();
        _logger.LogInformation("[TIMING] {Path} обработан за {ElapsedMs} мс",
            context.Request.Path, watch.ElapsedMilliseconds);

        // заголовки можно менять только до отправки тела ответа
        if (!context.Response.HasStarted)
            context.Response.Headers["X-Processing-Time-Ms"] = watch.ElapsedMilliseconds.ToString();
    }
}
```

`finally` гарантирует замер даже при исключении. Проверка
`!context.Response.HasStarted` обязательна: после начала ответа заголовки
добавлять нельзя — будет `InvalidOperationException`.

### Шаг 6. Контроллеры и маршруты

Класс-атрибут `[Route("api/[controller]")]` даёт базу, методы добавляют
хвост маршрута:

```csharp
[ApiController]
[Route("api/[controller]")]
public class CustomersController : ControllerBase
{
    private static readonly List<Customer> Customers = new() { /* примеры */ };

    [HttpGet]                                  // GET api/customers
    public IActionResult GetAll(string sortBy = "id", bool desc = false) { ... }

    [HttpGet("{id:int:min(1)}")]               // GET api/customers/1
    public IActionResult GetById(int id) { ... }        // 404, если нет

    [HttpPost]                                 // POST api/customers → 201
    public IActionResult Create([FromBody] Customer customer) { ... }

    [HttpPut("{id:int}")]                      // PUT api/customers/1 → 204
    public IActionResult Update(int id, [FromBody] Customer updated) { ... }

    [HttpDelete("{id:int}")]                   // DELETE api/customers/1 → 204
    public IActionResult Delete(int id) { ... }
}
```

Вложенный маршрут заказов клиента (требование ЛР 3):

```csharp
[HttpGet("customer/{customerId:int:min(1)}")]
public IActionResult GetByCustomer(int customerId) { ... }
// → GET api/orders/customer/1
```

**Ограничения маршрутов** (лучше запомнить):

| Ограничение | Пример | Что пропускает |
|---|---|---|
| `int` | `{id:int}` | только целое |
| `min(1)` | `{id:int:min(1)}` | целое ≥ 1 |
| `alpha`, `guid`, `length(2,10)` | `{code:alpha}` | буквы, GUID, длина |
| `regex(...)` | `{slug:regex(^[a-z-]+$)}` | по регулярке |

Неизвестное ограничение — исключение при старте (маршрут не создастся), поэтому
опечатки видны сразу.

### Шаг 7. Собрать конвейер в `Program.cs`

```csharp
var app = builder.Build();

// 1) ошибки — первыми, чтобы поймать всё ниже
app.UseMiddleware<ErrorHandlingMiddleware>();
// 2) логирование запросов
app.UseMiddleware<LoggingMiddleware>();
// 3) измерение времени
app.UseMiddleware<TimingMiddleware>();

app.UseStaticFiles();

app.UseRouting();                  // маршрутизация
app.UseCors("Frontend");           // появится в ЛР 8/9
app.UseRateLimiter();              // появится в ЛР 9
app.UseAuthentication();           // появится в ЛР 5
app.UseAuthorization();
app.UseAntiforgery();              // появится в ЛР 9

app.MapControllers();
app.MapGet("/status", () => Results.Ok(new { status = "API is running", utc = DateTime.UtcNow }));
```

Правило: **middleware, которым нужны данные маршрута (`UseCors`,
`UseRateLimiter`, `UseAuthorization`), ставятся после `UseRouting()`**;
`UseAuthentication` — строго перед `UseAuthorization`.

### Шаг 8. Проверка

```bash
dotnet run --project CustomerOrderApi
```

```bash
curl -i http://localhost:5020/status
# 200 {"status":"API is running","utc":"..."} + заголовок X-Processing-Time-Ms

curl -i http://localhost:5020/api/customers/1     # 200
curl -i http://localhost:5020/api/customers/999   # 404 из кода
curl -i http://localhost:5020/api/customers/0     # 404 от ограничения min(1)
curl -i http://localhost:5020/api/customers/abc   # 404 от int
```

В консоли на каждый запрос видно:

```
[REQUEST] GET /api/customers/1
[TIMING] /api/customers/1 обработан за 3 мс
[RESPONSE] 200 для GET /api/customers/1
```

Логи идут в обратном порядке: `Timing` закрывается раньше `Logging` — это
нормально, стек middleware разворачивается.

### Частые ошибки ЛР 3

| Симптом | Причина |
|---|---|
| 404 на всех маршрутах | нет `app.MapControllers()` или перепутан порядок `UseRouting` |
| `InvalidOperationException` про заголовки | попытка писать заголовок после `HasStarted` |
| Исключение не ловится | `ErrorHandlingMiddleware` зарегистрирован после проблемного звена |
| `/api/customers/0` возвращает 500 | ограничение не `min(1)`, а ручная проверка внутри |
| Кириллица в логах «кракозябрами» | консоль не UTF-8 (в VS — включить UTF-8 вывод) |

---

## 3. Лабораторная работа № 4 — EF Core, миграции, CRUD в SQL Server

**Цель:** заменить список в памяти на настоящую БД: подключить EF Core,
описать `DbContext`, настроить связи и начальные данные, создать миграцию,
перевести контроллеры на асинхронные запросы к таблицам.

**Результат:** база `CustomerOrderDb` с таблицами `Customers`, `Orders`;
миграция `InitialCreate`; `HasData`-сид; CRUD через `_context`; таблица
`__EFMigrationsHistory`.

### Шаг 1. Пакеты

```bash
dotnet add CustomerOrderApi package Microsoft.EntityFrameworkCore.SqlServer --version 8.0.8
dotnet add CustomerOrderApi package Microsoft.EntityFrameworkCore.Design --version 8.0.8
dotnet tool install --global dotnet-ef
```

* `SqlServer` — провайдер EF Core (сам EF Core приходит зависимостью);
* `Design` — нужен инструментам `dotnet ef` / Package Manager Console
  (в рантайме не используется, поэтому в `.csproj` стоит `PrivateAssets=all`).

### Шаг 2. Контекст базы данных

`Data/AppDbContext.cs`:

```csharp
public class AppDbContext : DbContext          // в ЛР 5 станет IdentityDbContext<IdentityUser>
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Order> Orders => Set<Order>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // один клиент — много заказов, удаление каскадом
        modelBuilder.Entity<Order>()
            .HasOne(o => o.Customer)
            .WithMany(c => c.Orders)
            .HasForeignKey(o => o.CustomerId)
            .OnDelete(DeleteBehavior.Cascade);

        // деньги — decimal(18,2)
        modelBuilder.Entity<Order>().Property(o => o.Amount).HasPrecision(18, 2);

        // email уникален
        modelBuilder.Entity<Customer>().HasIndex(c => c.Email).IsUnique();

        SeedData(modelBuilder);
    }

    private static void SeedData(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Customer>().HasData(
            new Customer { Id = 1, Name = "Иван Иванов",  Email = "ivan@example.com",  Phone = "+375291111111" },
            new Customer { Id = 2, Name = "Мария Петрова", Email = "maria@example.com", Phone = "+375292222222" },
            new Customer { Id = 3, Name = "Пётр Сидоров",  Email = "petr@example.com",  Phone = null });

        modelBuilder.Entity<Order>().HasData(
            new Order { Id = 1, CustomerId = 1, Product = "Ноутбук",    Amount = 50000m, CreatedAt = new DateTime(2025, 10, 10, 0, 0, 0, DateTimeKind.Utc) },
            new Order { Id = 2, CustomerId = 2, Product = "Смартфон",   Amount = 30000m, CreatedAt = new DateTime(2025, 12, 10, 0, 0, 0, DateTimeKind.Utc) },
            new Order { Id = 3, CustomerId = 1, Product = "Монитор",    Amount = 800m,   CreatedAt = new DateTime(2025, 11, 1,  0, 0, 0, DateTimeKind.Utc) },
            new Order { Id = 4, CustomerId = 3, Product = "Клавиатура", Amount = 150m,   CreatedAt = new DateTime(2025, 11, 20, 0, 0, 0, DateTimeKind.Utc) });
    }
}
```

Почему `HasData`, а не «вставить вручную после создания БД»: EF Core включает
данные прямо в миграцию (`InsertData`), поэтому они появляются ровно один раз,
и при повторных развёртываниях дублей не будет.

Почему даты захардкожены: в `HasData` нельзя вызывать `DateTime.UtcNow` —
миграция должна быть детерминированной, иначе EF Core на каждом запуске
видит «изменение модели».

### Шаг 3. Строка подключения

`appsettings.json`:

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Server=.\\SQLEXPRESS;Database=CustomerOrderDb;Trusted_Connection=True;TrustServerCertificate=True"
  }
}
```

* `Trusted_Connection=True` — Windows-аутентификация (SQL Express);
* для SQL Server в Docker — `User Id=sa;Password=...;Encrypt=False`;
* `TrustServerCertificate=True` — чтобы не ругался на самоподписанный сертификат.

### Шаг 4. Регистрация контекста

```csharp
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Не задана строка подключения ConnectionStrings:DefaultConnection");

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(connectionString, sql =>
        sql.EnableRetryOnFailure(5, TimeSpan.FromSeconds(5), null)));
```

`EnableRetryOnFailure` — страховка для Docker: контейнер SQL Server может
стартовать дольше API, и первые запросы падают с «сервер не найден».
EF Core сам повторит попытку 5 раз с паузой 5 с.

### Шаг 5. Создать миграцию

```bash
dotnet ef migrations add InitialCreate --project CustomerOrderApi \
    --startup-project CustomerOrderApi
```

Visual Studio → Package Manager Console:

```powershell
Add-Migration InitialCreate
```

Появляются три файла:

| Файл | Что внутри |
|---|---|
| `Migrations/20251201000000_InitialCreate.cs` | `Up()` — создать таблицы/индексы/сид, `Down()` — всё удалить |
| `..._InitialCreate.Designer.cs` | снимок модели **на момент этой миграции** |
| `AppDbContextModelSnapshot.cs` | снимок **текущей** модели — по нему считается следующая миграция |

Если что-то не так — миграцию удаляют и создают заново:

```bash
dotnet ef migrations remove --project CustomerOrderApi
```

### Шаг 6. Применить миграцию

```bash
dotnet ef database update --project CustomerOrderApi \
    --startup-project CustomerOrderApi
```

Или автоматически при старте приложения — в проекте это делает
`Data/DatabaseMigrationService.cs` (фоновый сервис):

```csharp
protected override async Task ExecuteAsync(CancellationToken stoppingToken)
{
    try { await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken); }
    catch (OperationCanceledException) { return; }

    const int maxAttempts = 10;
    for (var attempt = 1; attempt <= maxAttempts && !stoppingToken.IsCancellationRequested; attempt++)
    {
        try
        {
            using var scope = _services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            _logger.LogInformation("Применение миграций БД (попытка {Attempt}/{Max})", attempt, maxAttempts);
            await context.Database.MigrateAsync(stoppingToken);

            await IdentitySeeder.SeedAsync(_services, _configuration, _logger);   // ЛР 5
            return;
        }
        catch (Exception ex) when (attempt < maxAttempts)
        {
            _logger.LogWarning(ex, "Не удалось применить миграции, повтор через 5 с");
            await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
        }
    }
}

// регистрация
builder.Services.AddHostedService<DatabaseMigrationService>();
```

Почему в фоне, а не в `Main`: если БД недоступна, приложение всё равно
поднимется, отдаст `/health` = Unhealthy, и продолжит пытаться — это удобнее
в оркестраторах, чем «контейнер упал на старте».

### Шаг 7. Перевести контроллеры на БД

Контекст внедряется через конструктор, все операции — асинхронные:

```csharp
[ApiController]
[Route("api/[controller]")]
public class CustomersController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly ILogger<CustomersController> _logger;

    public CustomersController(AppDbContext context, ILogger<CustomersController> logger)
    {
        _context = context;
        _logger = logger;
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<Customer>>> GetAll(string sortBy = "id", bool desc = false)
    {
        IQueryable<Customer> query = _context.Customers.AsNoTracking();

        query = (sortBy.ToLowerInvariant(), desc) switch
        {
            ("name", true)  => query.OrderByDescending(c => c.Name),
            ("name", false) => query.OrderBy(c => c.Name),
            ("email", true) => query.OrderByDescending(c => c.Email),
            ("email", false)=> query.OrderBy(c => c.Email),
            (_, true)       => query.OrderByDescending(c => c.Id),
            _               => query.OrderBy(c => c.Id)
        };

        return Ok(await query.ToListAsync());
    }

    [HttpGet("{id:int:min(1)}")]
    public async Task<IActionResult> GetById(int id)
    {
        var customer = await _context.Customers
            .Include(c => c.Orders)      // подгрузка связанных заказов (JOIN)
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id);

        return customer is null
            ? NotFound(new { message = $"Клиент с Id={id} не найден" })
            : Ok(customer);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] Customer customer)
    {
        if (await _context.Customers.AnyAsync(c => c.Email == customer.Email))
            return Conflict(new { message = $"Клиент с email {customer.Email} уже существует" });

        _context.Customers.Add(customer);
        await _context.SaveChangesAsync();

        return CreatedAtAction(nameof(GetById), new { id = customer.Id }, customer);
    }
}
```

Что важно:

* `AsNoTracking()` — для чтения без изменения: EF не тратит память на
  отслеживание сущностей;
* `Include` — жадная загрузка навигации (без него `Orders` будет пустым);
* `SaveChangesAsync` — единственное место, где EF реально пишет в БД;
* `customer.Id` после `SaveChanges` заполнен — это `SCOPE_IDENTITY()` из SQL.

В `OrdersController` добавляется фильтрация и пагинация на стороне SQL:

```csharp
var query = _context.Orders.Include(o => o.Customer).AsNoTracking();

if (customerId.HasValue) query = query.Where(o => o.CustomerId == customerId.Value);
if (minAmount.HasValue)  query = query.Where(o => o.Amount >= minAmount.Value);
if (maxAmount.HasValue)  query = query.Where(o => o.Amount <= maxAmount.Value);
if (from.HasValue)       query = query.Where(o => o.CreatedAt >= from.Value);
if (to.HasValue)         query = query.Where(o => o.CreatedAt <= to.Value);

var total = await query.CountAsync();
var items = await query
    .OrderByDescending(o => o.CreatedAt)
    .Skip((page - 1) * pageSize)
    .Take(pageSize)
    .ToListAsync();
```

`Skip/Take` транслируются в `OFFSET/FETCH` — пагинация считается БД, а не
памятью приложения.

При создании заказа сервер сам ставит дату, а `Id` не доверяет клиенту:

```csharp
order.Id = 0;
order.CreatedAt = DateTime.UtcNow;
order.Customer = null;

_context.Orders.Add(order);
await _context.SaveChangesAsync();
```

### Шаг 8. Проверка

```bash
dotnet run --project CustomerOrderApi
```

```bash
curl http://localhost:5020/api/customers                     # 3 клиента из сида
curl http://localhost:5020/api/customers/1                   # с заказами
curl http://localhost:5020/api/orders/customer/1
curl "http://localhost:5020/api/orders?minAmount=1000&page=1&pageSize=5"

curl -X POST http://localhost:5020/api/customers \
     -H "Content-Type: application/json" \
     -d '{"name":"Сергей Новиков","email":"sergey@example.com"}'

curl -X POST http://localhost:5020/api/orders \
     -H "Content-Type: application/json" \
     -d '{"customerId":1,"product":"Принтер","amount":250.75}'
```

Проверка в БД (SSMS или `sqlcmd`):

```sql
SELECT * FROM __EFMigrationsHistory;     -- строка 20251201000000_InitialCreate
SELECT * FROM Customers;
SELECT * FROM Orders;
```

### Частые ошибки ЛР 4

| Симптом | Причина |
|---|---|
| `A network-related or instance-specific error` | неверное имя сервера / не запущена служба / выключен TCP/IP |
| `Login failed for user 'sa'` | неверный пароль или не включена SQL-аутентификация |
| `The certificate chain was issued by an authority that is not trusted` | нет `TrustServerCertificate=True` |
| `Pending model changes` при старте | модель изменили без новой миграции |
| Дубли клиентов при каждом запуске | сид сделан кодом, а не через `HasData` |
| `Invalid object name 'Customers'` | миграция не применена |
| Кириллица в БД как `???` | колонки `varchar` вместо `nvarchar` (EF по умолчанию делает `nvarchar`) |

---

## 4. Лабораторная работа № 5 — ASP.NET Identity + JWT

**Цель:** хранить пользователей и роли в БД через Identity, выдавать JWT при
входе, защищать маршруты атрибутами `[Authorize]` и проверкой ролей, создать
встроенного администратора.

**Результат:** `/api/auth/register`, `/api/auth/login` (возвращает токен),
`/api/secure/profile` (любой авторизованный), `/api/secure/adminonly` (только
Admin), 401 без токена и 403 при нехватке роли.

### Шаг 1. Пакеты

```bash
dotnet add CustomerOrderApi package Microsoft.AspNetCore.Identity.EntityFrameworkCore --version 8.0.8
dotnet add CustomerOrderApi package Microsoft.AspNetCore.Authentication.JwtBearer --version 8.0.8
```

`System.IdentityModel.Tokens.Jwt` отдельно ставить **не нужно** — он приходит
транзитивно с `JwtBearer`, классы `JwtSecurityToken` и `JwtSecurityTokenHandler`
доступны.

### Шаг 2. Контекст → IdentityDbContext

```csharp
public class AppDbContext : IdentityDbContext<IdentityUser>
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Order> Orders => Set<Order>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);   // обязательно! создаёт таблицы Identity
        // ... остальная конфигурация
    }
}
```

`base.OnModelCreating` — ключевая строка: без неё EF не узнает про
`AspNetUsers`, `AspNetRoles`, `AspNetUserRoles` и т. д.

### Шаг 3. Настройки JWT

`Configuration/JwtOptions.cs`:

```csharp
public class JwtOptions
{
    public const string SectionName = "Jwt";
    public string Key { get; set; } = string.Empty;
    public string Issuer { get; set; } = "CustomerOrderApi";
    public string Audience { get; set; } = "CustomerOrderApiClients";
    public int ExpiresInMinutes { get; set; } = 60;
}
```

`appsettings.json`:

```json
{
  "Jwt": {
    "Key": "SuperSecretKeyForDevDontUseInProd12345",
    "Issuer": "CustomerOrderApi",
    "Audience": "CustomerOrderApiClients",
    "ExpiresInMinutes": 500
  },
  "Admin": {
    "Email": "admin@example.com",
    "Password": "Admin123!"
  }
}
```

Ключ короче 32 байт для HMAC-SHA256 не годится — приложение специально
проверяет длину и падает с понятным сообщением:

```csharp
if (string.IsNullOrWhiteSpace(jwtOptions.Key) || Encoding.UTF8.GetByteCount(jwtOptions.Key) < 32)
    throw new InvalidOperationException("Секция Jwt:Key отсутствует или короче 32 символов...");
```

### Шаг 4. Identity и JWT в `Program.cs`

```csharp
builder.Services.AddIdentity<IdentityUser, IdentityRole>(options =>
{
    options.Password.RequireDigit = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireUppercase = false;
    options.Password.RequireNonAlphanumeric = false;
    options.Password.RequiredLength = 6;
    options.User.RequireUniqueEmail = true;

    // защита от перебора (пригодится в ЛР 9)
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
})
.AddEntityFrameworkStores<AppDbContext>()
.AddDefaultTokenProviders();

builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection(JwtOptions.SectionName));
var jwtOptions = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();

builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidAudience = jwtOptions.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.Key)),
            ClockSkew = TimeSpan.FromMinutes(1)
        };

        options.Events = new JwtBearerEvents
        {
            // SignalR передаёт токен в query-строке (WebSocket не умеет заголовки)
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                var path = context.HttpContext.Request.Path;
                if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/chatHub"))
                    context.Token = accessToken;
                return Task.CompletedTask;
            },
            OnAuthenticationFailed = context =>
            {
                context.HttpContext.RequestServices.GetRequiredService<ILogger<Program>>()
                    .LogWarning("Ошибка аутентификации: {Message}", context.Exception.Message);
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization();
builder.Services.AddScoped<ITokenService, TokenService>();
```

**Важный момент.** `AddIdentity` по умолчанию ставит **cookie**-схему по
умолчанию. Мы регистрируем `AddIdentity` (нужны `UserManager`, `RoleManager`,
`SignInManager`) и сразу же переопределяем схемы через `AddAuthentication` —
поэтому API работает на JWT, а cookie-схемы просто не используются.

### Шаг 5. Сервис токенов

`Services/TokenService.cs`:

```csharp
public (string Token, DateTime ExpiresAtUtc) CreateToken(IdentityUser user, IEnumerable<string> roles)
{
    var expiresAt = DateTime.UtcNow.AddMinutes(_options.ExpiresInMinutes > 0 ? _options.ExpiresInMinutes : 60);

    var claims = new List<Claim>
    {
        new(JwtRegisteredClaimNames.Sub, user.Id),
        new(ClaimTypes.NameIdentifier, user.Id),
        new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
        new(ClaimTypes.Name, user.UserName ?? user.Email ?? "user"),
        new(ClaimTypes.Email, user.Email ?? string.Empty),
        new(JwtRegisteredClaimNames.Email, user.Email ?? string.Empty)
    };

    foreach (var role in roles.Where(r => !string.IsNullOrWhiteSpace(r)).Distinct())
        claims.Add(new Claim(ClaimTypes.Role, role));

    var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.Key));
    var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

    var token = new JwtSecurityToken(
        issuer: _options.Issuer,
        audience: _options.Audience,
        claims: claims,
        notBefore: DateTime.UtcNow,
        expires: expiresAt,
        signingCredentials: credentials);

    return (new JwtSecurityTokenHandler().WriteToken(token), expiresAt);
}
```

Почему `ClaimTypes.Role`, а не просто `"role"`: `[Authorize(Roles = "Admin")]`
по умолчанию ищет claim типа `http://schemas.microsoft.com/ws/2008/06/identity/claims/role`,
то есть именно `ClaimTypes.Role`.

### Шаг 6. Контроллер аутентификации

```csharp
[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    public const string DefaultRole = "User";

    [HttpPost("register")]
    public async Task<IActionResult> Register([FromBody] RegisterRequest model)
    {
        if (await _userManager.FindByEmailAsync(model.Email) is not null)
            return BadRequest(new { message = "Пользователь с таким email уже существует" });

        var user = new IdentityUser { UserName = model.Email, Email = model.Email, EmailConfirmed = true };

        var result = await _userManager.CreateAsync(user, model.Password);
        if (!result.Succeeded)
            return BadRequest(new { message = "Не удалось создать пользователя",
                                   errors = result.Errors.Select(e => e.Description) });

        if (!await _roleManager.RoleExistsAsync(DefaultRole))
            await _roleManager.CreateAsync(new IdentityRole(DefaultRole));

        await _userManager.AddToRoleAsync(user, DefaultRole);

        return Ok(new { message = "User created successfully", userId = user.Id, email = user.Email });
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest model)
    {
        var user = await _userManager.FindByEmailAsync(model.Email);
        if (user is null) return Unauthorized(new { message = "Неверный email или пароль" });

        var signIn = await _signInManager.CheckPasswordSignInAsync(user, model.Password, lockoutOnFailure: true);
        if (!signIn.Succeeded) return Unauthorized(new { message = "Неверный email или пароль" });

        var roles = await _userManager.GetRolesAsync(user);
        var (token, expiresAt) = _tokenService.CreateToken(user, roles);

        return Ok(new AuthResponse
        {
            Token = token, UserId = user.Id, Email = user.Email ?? model.Email,
            Roles = roles.ToArray(), ExpiresAtUtc = expiresAt
        });
    }
}
```

Про безопасность: на неверный email и неверный пароль отвечаем **одинаково**
(«Неверный email или пароль») — иначе по разным ответам можно перебором
выяснить, какие email зарегистрированы. `lockoutOnFailure: true` включает
блокировку после 5 неудач.

### Шаг 7. Встроенный администратор и роли

`Data/IdentitySeeder.cs` — вызывается **после** миграций:

```csharp
public static async Task SeedAsync(IServiceProvider services, IConfiguration configuration, ILogger logger)
{
    using var scope = services.CreateScope();
    var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
    var userManager = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();

    foreach (var role in Roles)   // { "Admin", "User" }
    {
        if (!await roleManager.RoleExistsAsync(role))
            await roleManager.CreateAsync(new IdentityRole(role));
    }

    var adminEmail = configuration["Admin:Email"] ?? DefaultAdminEmail;
    var adminPassword = configuration["Admin:Password"] ?? DefaultAdminPassword;

    var admin = await userManager.FindByEmailAsync(adminEmail);
    if (admin is null)
    {
        admin = new IdentityUser { UserName = adminEmail, Email = adminEmail, EmailConfirmed = true };
        var createResult = await userManager.CreateAsync(admin, adminPassword);
        if (!createResult.Succeeded) { /* лог и выход */ return; }
    }

    if (!await userManager.IsInRoleAsync(admin, "Admin"))
        await userManager.AddToRoleAsync(admin, "Admin");
}
```

Пароль администратора берётся из конфигурации (`Admin:Password` или
переменная `Admin__Password`) — в Docker он задаётся через `.env`.

### Шаг 8. Защищённые маршруты

```csharp
[Authorize]                                   // весь контроллер
[ApiController]
[Route("api/[controller]")]
public class SecureController : ControllerBase
{
    [HttpGet("profile")]                      // доступен любому вошедшему
    public IActionResult Profile() => Ok(new
    {
        userId = User.FindFirstValue(ClaimTypes.NameIdentifier),
        email = User.FindFirstValue(ClaimTypes.Email),
        userName = User.Identity?.Name,
        roles = User.FindAll(ClaimTypes.Role).Select(c => c.Value),
        isAuthenticated = User.Identity?.IsAuthenticated ?? false
    });

    [Authorize(Roles = "Admin")]
    [HttpGet("adminonly")]
    public IActionResult AdminOnly() => Ok(new { message = "Only Admins can access this endpoint" });

    [Authorize(Roles = "User")]
    [HttpGet("useronly")]
    public IActionResult UserOnly() => Ok(new { message = "Only Users can access this endpoint" });
}
```

### Шаг 9. Миграция под Identity

После смены базового класса нужна новая миграция:

```bash
dotnet ef migrations add IdentityInitial --project CustomerOrderApi
dotnet ef database update --project CustomerOrderApi
```

В репозитории (где проект ещё не развёрнут) сразу создана одна общая
миграция `InitialCreate`, которая включает и таблицы Identity, и
`Customers`/`Orders`.

### Шаг 10. Проверка

```bash
# регистрация (получит роль User)
curl -X POST http://localhost:5020/api/auth/register \
     -H "Content-Type: application/json" \
     -d '{"email":"user@example.com","password":"User123!"}'

# вход администратора — получаем токен
curl -X POST http://localhost:5020/api/auth/login \
     -H "Content-Type: application/json" \
     -d '{"email":"admin@example.com","password":"Admin123!"}'
# {"token":"eyJhbGciOiJIUzI1NiIs...","roles":["Admin"],...}
```

```bash
TOKEN="<вставить token>"

# без токена — 401
curl -i http://localhost:5020/api/secure/profile

# с токеном — 200 и данные из claim'ов
curl -i http://localhost:5020/api/secure/profile -H "Authorization: Bearer $TOKEN"

# админ проходит, обычный пользователь получает 403
curl -i http://localhost:5020/api/secure/adminonly -H "Authorization: Bearer $TOKEN"
```

Swagger: кнопка **Authorize** → вставить `Bearer {токен}` → защищённые методы
работают прямо из UI (настройка в ЛР 6).

Разбор токена на <https://jwt.io> должен показать `iss`, `aud`, `exp`,
`role` и `email`.

### Частые ошибки ЛР 5

| Симптом | Причина |
|---|---|
| 401 даже с токеном | не совпали Issuer/Audience/Key при подписи и проверке |
| `IDX10653: The encryption algorithm ... key size ...` | ключ короче 32 байт |
| 403 у админа | роль не попала в claim (не `ClaimTypes.Role`) или не выдана пользователю |
| `No service for IUserStore` | не вызван `AddEntityFrameworkStores<AppDbContext>()` |
| Таблиц `AspNetUsers` нет | нет `base.OnModelCreating` или миграция не применена |
| Пароль не принимается при регистрации | политика Identity (цифра + строчная + 6 символов) |

---

## 5. Лабораторная работа № 6 — Swagger и вызов внешнего API

**Цель:** сделать самодокументируемый API (Swagger UI с авторизацией) и
научиться ходить во внешний HTTP-сервис через `IHttpClientFactory`.

**Результат:** `/swagger` с описанием, XML-комментариями и кнопкой Authorize;
`GET /api/currency/USD` возвращает курсы с `api.exchangerate-api.com`;
при недоступности внешнего API — 502 с понятным сообщением.

### Шаг 1. Пакет и XML-документация

```xml
<PackageReference Include="Swashbuckle.AspNetCore" Version="6.9.0" />

<PropertyGroup>
  <GenerateDocumentationFile>true</GenerateDocumentationFile>
  <!-- не требовать XML-комментарий у каждого публичного члена -->
  <NoWarn>$(NoWarn);1591</NoWarn>
</PropertyGroup>
```

Без `GenerateDocumentationFile` компилятор не создаст `.xml` и Swagger
покажет пустые описания.

### Шаг 2. Настройка SwaggerGen

```csharp
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Customer Order API",
        Version = "v1",
        Description = "API для управления клиентами и заказами с поддержкой JWT-аутентификации, " +
                      "курсов валют, фонового кеширования и чата (SignalR).",
        Contact = new OpenApiContact { Name = "Разработчик API", Email = "developer@example.com" },
        License = new OpenApiLicense { Name = "Учебный проект ПолесГУ" }
    });

    // XML-комментарии из кода
    var xmlFile = $"{Assembly.GetExecutingAssembly().GetName().Name}.xml";
    var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
    if (File.Exists(xmlPath))
        options.IncludeXmlComments(xmlPath, includeControllerXmlComments: true);
    else
        Console.WriteLine($"[Swagger] XML-документация не найдена: {xmlPath}");

    // авторизация по Bearer-токену
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        In = ParameterLocation.Header,
        Description = "Введите JWT-токен в формате: Bearer {токен}",
        Name = "Authorization",
        Type = SecuritySchemeType.ApiKey,
        Scheme = "Bearer"
    });

    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            Array.Empty<string>()
        }
    });
});
```

Почему `SecuritySchemeType.ApiKey` + `In = Header` + `Name = Authorization`, а
не `SecuritySchemeType.Http` с `Scheme = "Bearer"`: так работает и в Swagger UI
5.x из Swashbuckle 6.x без лишних манипуляций — пользователь вводит
`Bearer eyJ...` целиком, ровно в том виде, в котором это ждёт сервер.

### Шаг 3. Подключить UI

```csharp
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "Customer Order API v1");
        options.RoutePrefix = "swagger";
        options.DisplayRequestDuration();
    });
}
```

Swagger закрыт `IsDevelopment()` — в production схема API не должна быть
публичной. В Docker у контейнера стоит `ASPNETCORE_ENVIRONMENT: Development`,
поэтому `/swagger` доступен и там.

### Шаг 4. Описать методы в коде

```csharp
/// <summary>Получить клиента по идентификатору.</summary>
/// <param name="id">Идентификатор клиента (целое число, не меньше 1).</param>
/// <response code="200">Клиент найден.</response>
/// <response code="404">Клиент не найден.</response>
[HttpGet("{id:int:min(1)}")]
[ProducesResponseType(typeof(Customer), StatusCodes.Status200OK)]
[ProducesResponseType(StatusCodes.Status404NotFound)]
public async Task<IActionResult> GetById(int id) { ... }
```

`[ProducesResponseType]` даёт Swagger точные коды и типы ответов (их не
вывести из `IActionResult` автоматически).

### Шаг 5. Именованный HttpClient

```csharp
builder.Services.AddHttpClient(CurrencyService.HttpClientName, client =>   // "CurrencyClient"
{
    client.BaseAddress = new Uri(currencyOptions.BaseUrl);                 // https://api.exchangerate-api.com/v4/latest/
    client.Timeout = TimeSpan.FromSeconds(Math.Max(5, currencyOptions.TimeoutSeconds));
    client.DefaultRequestHeaders.Add("Accept", "application/json");
    client.DefaultRequestHeaders.Add("User-Agent", "CustomerOrderApi/1.0 (student lab)");
});
builder.Services.AddScoped<ICurrencyService, CurrencyService>();
```

Почему `IHttpClientFactory`, а не `new HttpClient()` в сервисе:

* фабрика сама управляет пулом сокетов и перерабатывает клиентов — нет
  «исчерпания сокетов» (socket exhaustion) при частом создании;
* `BaseAddress`, таймаут и заголовки задаются в одном месте;
* можно поменять адрес через конфигурацию, не пересобирая код.

### Шаг 6. Сервис получения курсов

```csharp
public class CurrencyService : ICurrencyService
{
    public const string HttpClientName = "CurrencyClient";

    private readonly HttpClient _httpClient;
    private readonly ILogger<CurrencyService> _logger;

    public CurrencyService(IHttpClientFactory httpClientFactory, ILogger<CurrencyService> logger)
    {
        _httpClient = httpClientFactory.CreateClient(HttpClientName);
        _logger = logger;
    }

    public async Task<CurrencyRates> GetRatesAsync(string baseCurrency, CancellationToken cancellationToken = default)
    {
        baseCurrency = (baseCurrency ?? string.Empty).Trim().ToUpperInvariant();
        if (baseCurrency.Length != 3 || !baseCurrency.All(char.IsLetter))
            throw new ArgumentException("Код валюты должен состоять из трёх букв, например USD.", nameof(baseCurrency));

        // относительный адрес склеивается с BaseAddress
        var response = await _httpClient.GetFromJsonAsync<ExchangeRateApiResponse>(baseCurrency, cancellationToken);

        if (response?.Rates is null || response.Rates.Count == 0)
        {
            _logger.LogWarning("Внешний API вернул пустой набор курсов для {BaseCurrency}", baseCurrency);
            return new CurrencyRates(baseCurrency, new Dictionary<string, decimal>(), DateTime.UtcNow);
        }

        return new CurrencyRates(
            string.IsNullOrWhiteSpace(response.Base) ? baseCurrency : response.Base,
            response.Rates,
            DateTime.UtcNow);
    }

    public class ExchangeRateApiResponse
    {
        [JsonPropertyName("base")]  public string Base { get; set; } = string.Empty;
        [JsonPropertyName("date")]  public string? Date { get; set; }
        [JsonPropertyName("rates")] public Dictionary<string, decimal>? Rates { get; set; }
    }
}
```

`GetFromJsonAsync` = GET + проверка статуса + десериализация, одна строка
вместо ручной работы с `HttpResponseMessage`.

### Шаг 7. Контроллер

```csharp
[ApiController]
[Route("api/[controller]")]
public class CurrencyController : ControllerBase
{
    [HttpGet("{baseCurrency}")]
    public async Task<IActionResult> GetRates(string baseCurrency, CancellationToken cancellationToken)
    {
        if (baseCurrency.Length != 3 || !baseCurrency.All(char.IsLetter))
            return BadRequest(new { message = "Код валюты должен состоять из трёх букв, например USD" });

        try
        {
            return Ok(await _currencyService.GetRatesAsync(baseCurrency, cancellationToken));
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Ошибка обращения к внешнему API курсов валют");
            return StatusCode(StatusCodes.Status502BadGateway, new
            {
                message = "Внешний сервис курсов валют недоступен. Попробуйте позже.",
                detail = "Проверьте подключение к интернету или базовый адрес CurrencyClient."
            });
        }
        catch (TaskCanceledException)
        {
            return StatusCode(StatusCodes.Status504GatewayTimeout,
                new { message = "Внешний сервис курсов валют не ответил вовремя." });
        }
    }
}
```

Коды выбраны осмысленно: **502** — «наш API жив, но у него не отвечает
внешний»; **504** — «внешний не уложился в таймаут». Отдавать в этих случаях
500 неправильно: ошибка не наша.

### Шаг 8. Проверка

```bash
dotnet run --project CustomerOrderApi
```

1. Открыть <http://localhost:5020/swagger> — видны группы
   Customers / Orders / Auth / Secure / Currency / Chat / Diagnostics,
   у методов есть описания из XML-комментариев.
2. Выполнить `POST /api/auth/login` из Swagger, скопировать `token`.
3. Нажать **Authorize**, ввести `Bearer {token}`, выполнить
   `GET /api/secure/profile` — 200.
4. Внешний API:

```bash
curl http://localhost:5020/api/currency/USD
# {"baseCurrency":"USD","rates":{"AED":3.67,"BYN":3.27,...},"updatedAtUtc":"..."}

curl -i http://localhost:5020/api/currency/US    # 400
```

5. Отключить интернет и снова вызвать `/api/currency/USD` — придёт **502**
   с сообщением, приложение не упадёт.

### Частые ошибки ЛР 6

| Симптом | Причина |
|---|---|
| Swagger пустой/404 | забыт `AddEndpointsApiExplorer()` или `UseSwagger()` не в Development |
| Нет описаний у методов | не включён `GenerateDocumentationFile` или `.xml` не рядом с dll |
| Кнопка Authorize не действует | не добавлен `AddSecurityRequirement` |
| `UnsupportedMediaType`/`NotFound` от внешнего API | `BaseAddress` без завершающего `/` |
| Курсы не приходят | провайдер недоступен (блокировка/лимит) — сработает 502 |
| `CS1998` в предупреждениях | метод `async` без `await` (в проекте отключено в `Directory.Build.props`) |

---

## 6. Лабораторная работа № 7 — асинхронность, BackgroundService, IMemoryCache

**Цель:** показать асинхронную обработку (`async/await` на всём пути) и
фоновый сервис, который сам периодически обновляет данные, а API отдаёт их из
кэша мгновенно.

**Результат:** `CurrencyBackgroundService` каждые N секунд тянет курсы USD и
кладёт их в `IMemoryCache`; `GET /api/cachedcurrency` отдаёт данные из памяти
(404, пока фоновая служба не успела загрузить); логи показывают циклы обновления.

### Шаг 1. Понять, что такое «асинхронность на всём пути»

```csharp
// контроллер
public async Task<IActionResult> GetRates(string baseCurrency, CancellationToken cancellationToken)
{
    var rates = await _currencyService.GetRatesAsync(baseCurrency, cancellationToken);
    return Ok(rates);
}

// сервис
var response = await _httpClient.GetFromJsonAsync<ExchangeRateApiResponse>(baseCurrency, cancellationToken);

// EF Core
var customers = await _context.Customers.ToListAsync();
```

Во время ожидания сети или диска поток **не блокируется** — Kestrel использует
его для других запросов. Если поставить `.Result` или `.Wait()`, поток встанет
(и в ASP.NET Core это ещё и гарантированный путь к дедлоку без
`SynchronizationContext` — просто бессмысленная трата потока).

Правила:

* `async`/`await` до самого «дна» — от контроллера до HTTP/БД;
* не `async void` (кроме обработчиков событий);
* `CancellationToken` пробрасывается везде, где есть I/O;
* `Task.Delay` вместо `Thread.Sleep`.

### Шаг 2. Обёртка над кэшем

`Services/CurrencyRatesCache.cs`:

```csharp
public class CurrencyRatesCache
{
    public const string DefaultCacheKey = "LatestRates";
    private readonly IMemoryCache _cache;

    public CurrencyRatesCache(IMemoryCache cache) => _cache = cache;

    public void Set(CurrencyRates rates, TimeSpan expiration, string cacheKey = DefaultCacheKey)
        => _cache.Set(cacheKey, rates, expiration);

    public bool TryGet(out CurrencyRates? rates, string cacheKey = DefaultCacheKey)
    {
        if (_cache.TryGetValue(cacheKey, out var value) && value is CurrencyRates typed)
        {
            rates = typed;
            return true;
        }

        rates = null;
        return false;
    }
}
```

Зачем отдельный класс-обёртка: и фоновый сервис, и контроллер работают с одним
и тем же ключом и типом, и никто не «изобретает» свой ключ строкой.
`IMemoryCache` потокобезопасен, регистрируется как singleton — поэтому обёртка
тоже singleton.

### Шаг 3. Фоновый сервис

`Services/CurrencyBackgroundService.cs`:

```csharp
public class CurrencyBackgroundService : BackgroundService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly CurrencyRatesCache _cache;
    private readonly ILogger<CurrencyBackgroundService> _logger;
    private readonly TimeSpan _interval;
    private readonly TimeSpan _cacheLifetime;

    public CurrencyBackgroundService(
        IServiceProvider serviceProvider,
        CurrencyRatesCache cache,
        ILogger<CurrencyBackgroundService> logger,
        IOptions<CurrencyWorkerOptions> options)
    {
        _serviceProvider = serviceProvider;
        _cache = cache;
        _logger = logger;

        var value = options.Value;
        _interval = TimeSpan.FromSeconds(Math.Max(5, value.RefreshIntervalSeconds));
        // данные живут в кэше минимум вдвое дольше интервала обновления,
        // но не меньше 10 минут
        _cacheLifetime = TimeSpan.FromTicks(Math.Max(_interval.Ticks * 2, TimeSpan.FromMinutes(10).Ticks));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("CurrencyBackgroundService запущен, интервал обновления: {Interval}", _interval);

        try { await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken); }
        catch (OperationCanceledException) { return; }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // CurrencyService — scoped: создаём scope на итерацию
                using var scope = _serviceProvider.CreateScope();
                var currencyService = scope.ServiceProvider.GetRequiredService<ICurrencyService>();

                var rates = await currencyService.GetRatesAsync("USD", stoppingToken);
                if (rates.Rates.Count > 0)
                {
                    _cache.Set(rates, _cacheLifetime);
                    _logger.LogInformation("Курсы валют обновлены: {Time}, записей: {Count}",
                        DateTimeOffset.Now, rates.Rates.Count);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // одна неудачная итерация не должна убивать всю службу
                _logger.LogError(ex, "Ошибка при обновлении курсов валют");
            }

            try { await Task.Delay(_interval, stoppingToken); }
            catch (OperationCanceledException) { break; }
        }

        _logger.LogInformation("CurrencyBackgroundService остановлен");
    }
}
```

Три важных момента:

1. **`CreateScope`** — `BackgroundService` живёт всё время работы приложения,
   это singleton. Зависимости с `scoped`-временем жизни (DbContext,
   `ICurrencyService`) напрямую внедрять нельзя — только через scope.
2. **`try/catch` вокруг итерации** — упавший внешний API не должен ронять
   службу; следующая итерация попробует снова.
3. **`stoppingToken`** — при остановке приложения цикл корректно завершается,
   а не «висит» до следующего `Task.Delay`.

Настройки:

```csharp
public class CurrencyWorkerOptions
{
    public int RefreshIntervalSeconds { get; set; } = 300;                  // 5 минут
    public string BaseUrl { get; set; } = "https://api.exchangerate-api.com/v4/latest/";
    public int TimeoutSeconds { get; set; } = 15;
}
```

`appsettings.Development.json` — для демонстрации интервал уменьшен:

```json
{ "Currency": { "RefreshIntervalSeconds": 60 } }
```

### Шаг 4. Регистрация

```csharp
builder.Services.Configure<CurrencyWorkerOptions>(builder.Configuration.GetSection("Currency"));

builder.Services.AddMemoryCache();                       // IMemoryCache
builder.Services.AddSingleton<CurrencyRatesCache>();      // обёртка
builder.Services.AddHostedService<CurrencyBackgroundService>();
```

### Шаг 5. Контроллер чтения кэша

```csharp
[ApiController]
[Route("api/[controller]")]
public class CachedCurrencyController : ControllerBase
{
    private readonly CurrencyRatesCache _cache;

    public CachedCurrencyController(CurrencyRatesCache cache) => _cache = cache;

    [HttpGet]
    [EnableRateLimiting("api")]                            // ЛР 9
    public IActionResult GetLatestRates()
    {
        if (_cache.TryGet(out var rates))
            return Ok(rates);

        return NotFound(new { message = "Данные о курсах валют ещё не загружены" });
    }
}
```

`GET /api/cachedcurrency` **не делает сетевой запрос** — только чтение из
памяти. Поэтому он отвечает за микросекунды и не зависит от доступности
внешнего API.

### Шаг 6. Проверка

```bash
dotnet run --project CustomerOrderApi
```

```bash
# 1) в первые ~2 секунды — данных ещё нет
curl -i http://localhost:5020/api/cachedcurrency
# 404 {"message":"Данные о курсах валют ещё не загружены"}

# 2) через несколько секунд — данные появились
curl http://localhost:5020/api/cachedcurrency
# {"baseCurrency":"USD","rates":{...},"updatedAtUtc":"..."}

# 3) повторный вызов — те же данные, мгновенно
curl http://localhost:5020/api/cachedcurrency
```

В консоли:

```
info: CurrencyBackgroundService[0]
      CurrencyBackgroundService запущен, интервал обновления: 00:01:00
info: CurrencyService[0]
      Получены курсы валют (161 шт.) для USD
info: CurrencyBackgroundService[0]
      Курсы валют обновлены: 06.12.2025 18:40:12 +03:00, записей: 161
```

Отключить интернет и подождать цикл — появится `Ошибка при обновлении курсов
валют`, но старые данные из кэша продолжат отдаваться, а приложение будет
работать.

### Частые ошибки ЛР 7

| Симптом | Причина |
|---|---|
| `Cannot resolve scoped service from root provider` | нет `CreateScope` в BackgroundService |
| `/api/cachedcurrency` всегда 404 | служба не зарегистрирована через `AddHostedService` |
| Данные «пропадают» через время | время жизни кэша меньше интервала обновления |
| Служба падает после первой ошибки | нет `try/catch` внутри `while` |
| В логах «зациклено» каждые 5 секунд | `RefreshIntervalSeconds` взят из Development-настроек |
| Приложение висит при остановке | `Task.Delay` без `stoppingToken` |

---

## 7. Лабораторная работа № 8 — чат на SignalR

**Цель:** реализовать обмен сообщениями в реальном времени: общий чат,
приват с администратором, приват с выбранным пользователем, комнаты (группы),
историю в БД, подключение по JWT и HTML-страницу клиента.

**Результат:** хаб `/chatHub`, страница `/chat.html`, таблица `ChatMessages`,
REST-доступ к истории, список онлайн-пользователей.

### Шаг 1. Как устроен SignalR

```
Браузер  ──WebSocket (fallback: SSE → Long Polling)──▶  /chatHub  ──▶  ChatHub
   │                                                                     │
   │  invoke("SendMessageToAll", "текст")                                ├─ реестр подключений
   │  on("ReceiveMessage", (user, text, time) => ...)                    ├─ БД (история)
   │                                                                     └─ санитизация (ЛР 9)
   └─ REST /api/chat/history (история без подключения к хабу)
```

Клиент **вызывает методы** хаба (`invoke`), сервер **вызывает обработчики
клиента** (`on`). Никакого ручного парсинга кадров WebSocket не нужно.

### Шаг 2. Модель сообщения и таблица

`Models/ChatMessage.cs`:

```csharp
public class ChatMessage
{
    public long Id { get; set; }
    public Guid ClientMessageId { get; set; }          // ключ идемпотентности

    [MaxLength(450)] public string FromUserId { get; set; } = "anonymous";
    [MaxLength(100)] public string FromUsername { get; set; } = string.Empty;

    [MaxLength(450)] public string? ToUserId { get; set; }      // приват
    [MaxLength(100)] public string? ToUsername { get; set; }

    [MaxLength(100)] public string? GroupName { get; set; }     // комната

    [Required, MaxLength(4000)] public string Text { get; set; } = string.Empty;
    public DateTime SentAt { get; set; }
    public bool IsRead { get; set; }
}
```

`AppDbContext`:

```csharp
public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();

modelBuilder.Entity<ChatMessage>(builder =>
{
    builder.HasKey(m => m.Id);
    builder.Property(m => m.Text).HasMaxLength(4000);
    builder.HasIndex(m => new { m.GroupName, m.SentAt });    // история комнаты
    builder.HasIndex(m => new { m.ToUserId, m.SentAt });     // личные
    builder.HasIndex(m => new { m.FromUserId, m.SentAt });   // отправленные
});
```

Индексы — не украшение: история всегда выбирается «по комнате/получателю +
сортировка по времени», без индексов это полный скан при росте таблицы.

Миграция:

```bash
dotnet ef migrations add Chat --project CustomerOrderApi
dotnet ef database update --project CustomerOrderApi
```

(В репозитории таблица уже входит в общую `InitialCreate`.)

### Шаг 3. Реестр подключений

`Services/ChatConnectionRegistry.cs` — потокобезопасные словари
`ConnectionId → пользователь` и `пользователь → набор ConnectionId`
(один человек может сидеть с телефона и компьютера):

```csharp
public class ChatConnectionRegistry
{
    private readonly ConcurrentDictionary<string, ChatUser> _byConnection = new();
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, byte>> _byUser = new();

    public void Register(string connectionId, string username, string userId, IReadOnlyCollection<string>? roles = null)
    {
        _byConnection[connectionId] = new ChatUser(username, userId, roles ?? Array.Empty<string>());
        _byUser.GetOrAdd(username, _ => new ConcurrentDictionary<string, byte>())[connectionId] = 0;
    }

    public ChatUser? FindByConnection(string connectionId)
        => _byConnection.TryGetValue(connectionId, out var user) ? user : null;

    public IReadOnlyCollection<string> GetConnections(string username)
        => _byUser.TryGetValue(username, out var connections) ? connections.Keys.ToArray() : Array.Empty<string>();

    public ChatUser? Remove(string connectionId)
    {
        if (!_byConnection.TryRemove(connectionId, out var user)) return null;

        if (_byUser.TryGetValue(user.Username, out var connections))
        {
            connections.TryRemove(connectionId, out _);
            if (connections.IsEmpty) _byUser.TryRemove(user.Username, out _);
        }

        return user;
    }

    public Dictionary<string, int> GetOnlineUsers()
        => _byUser.ToDictionary(pair => pair.Key, pair => pair.Value.Count);
}
```

Регистрируется как **singleton**: у каждого SignalR-подключения создаётся
новый экземпляр хаба (scoped), и общее состояние должно жить вне него.

### Шаг 4. Хаб

`Hubs/ChatHub.cs` — кратко, полный код в репозитории:

```csharp
[Authorize]                                   // только с JWT (ЛР 5/8)
public class ChatHub : Hub
{
    public const string AdminUserName = "admin@example.com";

    public ChatHub(ChatConnectionRegistry registry, AppDbContext db,
                   IMessageSanitizer sanitizer, ILogger<ChatHub> logger) { ... }

    // 1) регистрация имени + история общего чата
    public async Task Register(string? username)
    {
        var fallback = Context.User?.FindFirst(ClaimTypes.Email)?.Value
                       ?? Context.User?.Identity?.Name ?? "Guest";

        var displayName = string.IsNullOrWhiteSpace(username)
            ? fallback : _sanitizer.Sanitize(username, 60);

        var roles = Context.User?.FindAll(ClaimTypes.Role).Select(c => c.Value).ToArray() ?? Array.Empty<string>();
        _registry.Register(Context.ConnectionId, displayName, Context.UserIdentifier ?? "anonymous", roles);

        await Clients.Caller.SendAsync("Registered", displayName);
        await Clients.All.SendAsync("ReceiveSystemMessage", $"{displayName} подключился");

        var history = await _db.ChatMessages
            .Where(m => m.GroupName == null && m.ToUserId == null)
            .OrderByDescending(m => m.SentAt).Take(20)
            .OrderBy(m => m.SentAt).AsNoTracking().ToListAsync();

        await Clients.Caller.SendAsync("LoadHistory", history);
    }

    // 2) общий чат
    public async Task SendMessageToAll(string message)
    {
        var user = RequireRegistered();
        var text = _sanitizer.Sanitize(message);
        if (string.IsNullOrWhiteSpace(text)) return;

        var entity = new ChatMessage
        {
            ClientMessageId = Guid.NewGuid(), FromUserId = user.UserId,
            FromUsername = user.Username, Text = text, SentAt = DateTime.UtcNow
        };

        _db.ChatMessages.Add(entity);
        await _db.SaveChangesAsync();

        await Clients.All.SendAsync("ReceiveMessage", user.Username, entity.Text, entity.SentAt);
    }

    // 3) приват администратору
    public async Task SendMessageToAdmin(string message)
    {
        var user = RequireRegistered();
        await SendPrivateAsync(user, AdminUserName, AdminUserName, message);
    }

    // 4) приват конкретному пользователю по имени
    public async Task SendPrivateMessage(string toUsername, string message)
    {
        var user = RequireRegistered();
        var target = _sanitizer.Sanitize(toUsername, 60);
        if (string.IsNullOrWhiteSpace(target)) { /* сообщение об ошибке */ return; }

        await SendPrivateAsync(user, target, target, message);
    }

    // 5) комнаты
    public async Task JoinGroup(string groupName)
    {
        var user = RequireRegistered();
        var group = NormalizeGroupName(groupName);
        if (group is null) return;

        await Groups.AddToGroupAsync(Context.ConnectionId, group);

        var history = await _db.ChatMessages
            .Where(m => m.GroupName == group)
            .OrderByDescending(m => m.SentAt).Take(20)
            .OrderBy(m => m.SentAt).AsNoTracking().ToListAsync();

        await Clients.Caller.SendAsync("LoadHistory", history);
        await Clients.Group(group).SendAsync("ReceiveSystemMessage", $"{user.Username} присоединился к комнате {group}");
    }

    public async Task LeaveGroup(string groupName) { /* RemoveFromGroupAsync + уведомление */ }

    public async Task SendMessageToGroup(string groupName, string message) { /* сохранить + Clients.Group(...) */ }

    // 6) онлайн-пользователи
    public Task<Dictionary<string, int>> GetOnlineUsers()
        => Task.FromResult(_registry.GetOnlineUsers());

    // 7) отключение
    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var user = _registry.Remove(Context.ConnectionId);
        if (user is not null && _registry.GetConnections(user.Username).Count == 0)
            await Clients.All.SendAsync("ReceiveSystemMessage", $"{user.Username} отключился");

        await base.OnDisconnectedAsync(exception);
    }

    private ChatUser RequireRegistered()
        => _registry.FindByConnection(Context.ConnectionId)
           ?? throw new HubException("Сначала вызовите Register с отображаемым именем");
}
```

Ключевые решения:

* **`Register` отдельно от `OnConnectedAsync`** — имя пользователя приходит
  первым вызовом, до этого сообщения от него не принимаются
  (`RequireRegistered` бросает `HubException` — клиент увидит понятную ошибку);
* **приват доставляется на все подключения получателя**, а отправителю
  приходит `PrivateMessageSent` — у него тоже есть «копия» сообщения;
* **история при выдаче** — 20 последних, затем пересортировка по возрастанию
  (`OrderByDescending` + `Take` + `OrderBy`) — это правильный способ взять
  «последние N в хронологическом порядке»;
* **`Groups`** — встроенный механизм SignalR для комнат, не нужен свой словарь.

### Шаг 5. Регистрация SignalR и токен из query

```csharp
builder.Services.AddSignalR(options =>
{
    options.MaximumReceiveMessageSize = 32 * 1024;                        // 32 КБ на сообщение
    options.EnableDetailedErrors = builder.Environment.IsDevelopment();   // подробности только в dev
});
builder.Services.AddSingleton<ChatConnectionRegistry>();

// ...
app.MapHub<ChatHub>("/chatHub");
```

Приём JWT из query (уже в `AddJwtBearer` из ЛР 5):

```csharp
OnMessageReceived = context =>
{
    var accessToken = context.Request.Query["access_token"];
    if (!string.IsNullOrEmpty(accessToken) &&
        context.HttpContext.Request.Path.StartsWithSegments("/chatHub"))
        context.Token = accessToken;
    return Task.CompletedTask;
}
```

Почему это нужно: браузерный WebSocket **не позволяет** задать заголовок
`Authorization` при апгрейде соединения, поэтому SignalR-клиент передаёт токен
в query. Чтобы токен не утёк в логи, `LoggingMiddleware` маскирует параметры с
`token`/`password` (ЛР 3/9).

### Шаг 6. REST-доступ к истории

`Controllers/ChatController.cs`:

```csharp
[Authorize]
[ApiController]
[Route("api/[controller]")]
public class ChatController : ControllerBase
{
    [HttpGet("history")]                      // последние сообщения общего чата
    public async Task<IActionResult> GetGeneralHistory(int take = 50) { ... }

    [HttpGet("group/{group}")]                // история комнаты
    public async Task<IActionResult> GetGroupHistory(string group, int take = 50) { ... }

    [HttpGet("private/{with}")]               // переписка текущего пользователя с кем-то
    public async Task<IActionResult> GetPrivateHistory(string with, int take = 50) { ... }
}
```

`take` ограничивается `Math.Clamp(take, 1, 100)` — клиент не вытянет всю
таблицу одним запросом.

### Шаг 7. Клиентская страница

`wwwroot/chat.html` + локальная копия клиента
`wwwroot/lib/signalr.min.js` (пакет `@microsoft/signalr` 8.0.7). Локальная
копия нужна, чтобы страница работала без CDN и в закрытой сети.

```javascript
const connection = new signalR.HubConnectionBuilder()
    .withUrl("/chatHub", {
        accessTokenFactory: () => localStorage.getItem("customerOrderApi.jwt") ?? ""
    })
    .withAutomaticReconnect([0, 2000, 5000, 10000, 20000])
    .build();

connection.on("Registered", (name) => { currentUser = name; });
connection.on("ReceiveMessage", (user, text, time) => addMessage("", `${user}: ${text}`, time));
connection.on("ReceivePrivateMessage", (user, text, time) => addMessage("private", `[Приват] ${user}: ${text}`, time));
connection.on("PrivateMessageSent", (to, text, time) => addMessage("private", `[Вы → ${to}] ${text}`, time));
connection.on("ReceiveSystemMessage", (text) => addMessage("system", `[Система] ${text}`));
connection.on("LoadHistory", (messages) => messages.forEach(m =>
    addMessage("history", `${m.fromUsername}: ${m.text}`, m.sentAt)));

await connection.start();
await connection.invoke("Register", currentUser);
```

Все сообщения вставляются через `textContent` / `createTextNode`, а не
`innerHTML` — это клиентский уровень защиты от XSS (ЛР 9).

Вход на странице делает `POST /api/auth/login`, кладёт токен в `localStorage`,
и только потом строит подключение. При обрыве связи `withAutomaticReconnect`
переподключается и заново вызывает `Register`.

### Шаг 8. Проверка (два окна)

1. `dotnet run --project CustomerOrderApi`.
2. Открыть <http://localhost:5020/chat.html> в обычном окне — войти как
   `admin@example.com` / `Admin123!`.
3. Открыть в приватном окне — зарегистрировать `user@example.com` / `User123!`.
4. **Общий чат:** сообщение из окна пользователя видно в обоих окнах и
   сохраняется в БД.
5. **Приват с админом:** режим «Чат с администратором» — сообщение видит только
   админ, у отправителя — копия.
6. **Комнаты:** админ заходит в `Support`, пользователь в `General` — сообщения
   не пересекаются.
7. **Приват по имени:** пользователь → `admin@example.com`.
8. Закрыть вкладку — остальные получают «… отключился».
9. История через REST:

```bash
curl http://localhost:5020/api/chat/history -H "Authorization: Bearer $TOKEN"
curl http://localhost:5020/api/chat/group/Support -H "Authorization: Bearer $TOKEN"
```

10. Перезапустить приложение и войти снова — история сообщений на месте
    (это и есть смысл хранения в `ChatMessages`).

### Частые ошибки ЛР 8

| Симптом | Причина |
|---|---|
| `401` при подключении к `/chatHub` | токен не передаётся в `accessTokenFactory` или не настроен `OnMessageReceived` |
| `HubException: Сначала вызовите Register` | клиент не вызвал `Register` после `start()` |
| Сообщения не доходят между окнами | разные комнаты/пользователи (проверьте режим на странице) |
| `Failed to complete negotiation with the server` | не вызван `app.MapHub<ChatHub>("/chatHub")` |
| История пустая после перезапуска | сообщения не сохранялись в БД (`SaveChangesAsync` не вызывается) |
| Соединение падает сразу | `[Authorize]` на хабе, но клиент не авторизован |
| В логах виден токен | не работает маскирование query-параметров |

### Масштабирование (теория из ЛР 8)

Один экземпляр хранит подключения в памяти. За балансировщиком с двумя
инстансами сообщение, отправленное на сервер A, не увидят клиенты сервера B.
Решения:

* **Redis backplane:** `AddSignalR().AddStackExchangeRedis("<connection>")` —
  серверы пересылают сообщения друг другу;
* **Azure SignalR Service** — управляемый сервис, снимает нагрузку с API;
* **sticky sessions** — обязательны при Long Polling;
* реестр подключений и историю — в общее хранилище (история уже в SQL).

---

## 8. Лабораторная работа № 9 — безопасность

**Цель:** закрыть четыре класса уязвимостей и добавить общий слой валидации:
SQL-инъекции, XSS, CSRF, перебор/DoS; Data Annotations, глобальные фильтры,
безопасная обработка ошибок и маскирование секретов в логах.

**Результат:** параметризованный поиск, `MessageSanitizer`, antiforgery в
конвейере, `ValidateModelAttribute` + `AttackDetectionFilter`, rate limiting
(429), маскирование паролей, тесты.

### Часть 1. SQL-инъекции

**Как атакуют:** собирают запрос конкатенацией.

```csharp
// ТАК ДЕЛАТЬ НЕЛЬЗЯ
var sql = "SELECT * FROM Customers WHERE Name = '" + name + "'";
// name = "'; DROP TABLE Customers; --"
```

**Как правильно:** LINQ/параметры, ввод — всегда значение, не код:

```csharp
[HttpGet("search")]
public async Task<IActionResult> Search(string name)
{
    if (string.IsNullOrWhiteSpace(name)) return Ok(Array.Empty<Customer>());

    // EF Core транслирует Contains в параметризованный LIKE —
    // ввод не может стать частью SQL-кода
    var customers = await _context.Customers
        .AsNoTracking()
        .Where(c => c.Name.Contains(name))
        .OrderBy(c => c.Name)
        .ToListAsync();

    return Ok(customers);
}
```

Если «сырой» SQL всё-таки нужен — только с параметрами:

```csharp
var customers = await _context.Customers
    .FromSqlInterpolated($"SELECT * FROM Customers WHERE Name = {name}")
    .ToListAsync();
```

`FromSqlInterpolated` превращает интерполяцию в параметры `@p0`; обычная
`FromSql($"... {name} ...")` тоже безопасна (это API с `FormattableString`), а
вот `FromSqlRaw` со склейкой строки — нет.

В `CustomersController` нет ни одного места, где SQL собирается строкой.
GitHub-образцов «уязвимой» версии в проекте нет намеренно.

**Проверка:**

```bash
curl "http://localhost:5020/api/customers/search?name='; DROP TABLE Customers; --"
# 200 OK, [] (пустой массив) — таблица цела
curl "http://localhost:5020/api/customers/search?name=Иван"
```

### Часть 2. XSS — три уровня

**3.1. Санитизация на сервере** (`Services/MessageSanitizer.cs`):

```csharp
result = BlockTagsRegex().Replace(result, string.Empty);       // <script>…</script>, <iframe>, <style>
result = AnyTagRegex().Replace(result, string.Empty);          // любые оставшиеся теги
result = DangerousSchemeRegex().Replace(result, string.Empty); // javascript:, vbscript:, data:
result = InlineHandlerRegex().Replace(result, string.Empty);   // onerror=, onload=…

result = WebUtility.HtmlDecode(result).Trim();                 // &amp; → &
if (result.Length > maxLength) result = result[..maxLength];
```

Все сообщения хаба проходят `Sanitize` **до** сохранения в БД — то есть даже
старые сообщения при загрузке истории безопасны.

`IsSuspicious` используется для детекции (лог), а не для блокировки:

```csharp
return AnyTagRegex().IsMatch(input)
       || DangerousSchemeRegex().IsMatch(input)
       || InlineHandlerRegex().IsMatch(input)
       || SqlInjectionRegex().IsMatch(input)
       || SqlKeywordRegex().IsMatch(input);
```

**3.2. Безопасный вывод на клиенте:** только `textContent`/`createTextNode`,
никакого `innerHTML`:

```javascript
li.appendChild(document.createTextNode(text));
```

**3.3. Тесты** (`CustomerOrderApi.Tests/MessageSanitizerTests.cs`):

```csharp
[Theory]
[InlineData("<script>alert('xss')</script>")]
[InlineData("<img src=x onerror=alert(1)>")]
[InlineData("<a href=\"javascript:evil()\">link</a>")]
public void Sanitize_RemovesHtmlAndScripts(string input)
{
    var result = _sanitizer.Sanitize(input);
    Assert.DoesNotContain("<", result);
    Assert.DoesNotContain("javascript:", result, StringComparison.OrdinalIgnoreCase);
}
```

### Часть 3. CSRF

CSRF актуален для **cookie**-аутентификации: браузер сам приложит cookie к
запросу с чужого сайта. Наш API на JWT в заголовке `Authorization` — браузер
такой заголовок автоматически не добавляет, поэтому классический CSRF не
срабатывает. Тем не менее защита заложена:

```csharp
// Program.cs
builder.Services.AddAntiforgery(options => options.HeaderName = "X-CSRF-TOKEN");
// ...
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();
```

`UseAntiforgery()` проверяет токен только у эндпоинтов с метаданными
антифорджери (`[ValidateAntiForgeryToken]` / `[RequireAntiforgeryToken]`),
поэтому на текущие JSON-методы он не влияет. Если появится form-обработчик:

```csharp
[HttpPost]
[ValidateAntiForgeryToken]
public IActionResult Create([FromForm] SomeModel model) { ... }
```

и клиент отправляет токен в заголовке `X-CSRF-TOKEN`.

Дополнительно: все изменяющие методы защищены `[Authorize]` — без своего
токена запрос не пройдёт.

### Часть 4. Валидация: Data Annotations

Модели уже содержат правила:

```csharp
[Required(ErrorMessage = "Имя обязательно")]
[StringLength(100, ErrorMessage = "Имя не должно превышать 100 символов")]
public string Name { get; set; }

[EmailAddress(ErrorMessage = "Некорректный email")]
[StringLength(150)]
public string Email { get; set; }

[Range(0.01, 100_000_000, ErrorMessage = "Сумма заказа должна быть положительной")]
public decimal Amount { get; set; }
```

### Часть 5. Глобальные фильтры

**`ValidateModelAttribute`** — один раз вместо `if (!ModelState.IsValid)` в
каждом методе:

```csharp
public class ValidateModelAttribute : ActionFilterAttribute
{
    public override void OnActionExecuting(ActionExecutingContext context)
    {
        if (!context.ModelState.IsValid)
        {
            var problem = new ValidationProblemDetails(context.ModelState)
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Некорректные входные данные",
                Type = "https://tools.ietf.org/html/rfc7231#section-6.5.1",
                Instance = context.HttpContext.Request.Path
            };

            context.Result = new BadRequestObjectResult(problem);
        }
    }
}
```

**`AttackDetectionFilter`** — рекурсивно обходит строки модели и пишет
предупреждение при подозрительных сигнатурах:

```csharp
private static readonly Regex SuspiciousPattern = new(
    @"('|--|;|/\*|\*/|<\s*script|javascript:|onerror\s*=|drop\s+table|union\s+select|exec\s*\()",
    RegexOptions.IgnoreCase | RegexOptions.Compiled);
```

Обход ограничен моделями приложения и глубиной 5, чтобы фильтр не лез в
`CancellationToken`, `HttpContext` и прочие служебные объекты.

**Регистрация:**

```csharp
builder.Services.AddControllers(options =>
{
    options.Filters.Add<ValidateModelAttribute>();
    options.Filters.Add<AttackDetectionFilter>();
})
.ConfigureApiBehaviorOptions(options =>
{
    options.SuppressModelStateInvalidFilter = true;   // заменён глобальным фильтром
    options.InvalidModelStateResponseFactory = context =>
    {
        var problem = new ValidationProblemDetails(context.ModelState)
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "Некорректные входные данные",
            Instance = context.HttpContext.Request.Path
        };
        return new BadRequestObjectResult(problem);
    };
});
```

`SuppressModelStateInvalidFilter = true` убирает двойную обработку: иначе
`[ApiController]` отклонил бы запрос первым, и наш фильтр не сработал бы.

### Часть 6. Безопасная обработка ошибок

```csharp
public async Task Invoke(HttpContext context)
{
    try { await _next(context); }
    catch (Exception ex)
    {
        _logger.LogError(ex, "Необработанное исключение ...");

        context.Response.StatusCode = 500;
        context.Response.ContentType = "application/problem+json";

        var problem = new
        {
            type = "https://tools.ietf.org/html/rfc7231#section-6.6.1",
            title = "Произошла ошибка при обработке запроса",
            status = 500,
            detail = _environment.IsDevelopment() ? ex.Message : null,   // ← ключевое
            traceId = context.TraceIdentifier
        };

        await context.Response.WriteAsync(JsonSerializer.Serialize(problem));
    }
}
```

В production стектрейс и текст исключения не уходят клиенту: они могут
содержать пути, версии, фрагменты SQL. `traceId` позволяет найти в логах
именно этот запрос.

Дополнительно в `Program.cs`: `AddProblemDetails()` + `UseExceptionHandler()`
для встроенной обработки (в том числе ошибок привязки модели).

**Проверка:**

```bash
curl -i http://localhost:5020/api/diagnostics/throw
# 500, ProblemDetails; в Development — detail с текстом исключения,
# в Production — detail: null
```

### Часть 7. Rate limiting

```csharp
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    // API: 60 запросов/мин на IP
    options.AddPolicy("api", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 60,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));

    // Аутентификация: 5 попыток за 10 с — защита от перебора пароля
    options.AddPolicy("auth", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromSeconds(10),
                QueueLimit = 0,
                AutoReplenishment = true
            }));

    // Глобальный лимит — 300/мин на IP
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 300, Window = TimeSpan.FromMinutes(1), AutoReplenishment = true
            }));
});
```

**Порядок в конвейере — критичен:**

```csharp
app.UseRouting();
app.UseRateLimiter();        // ← обязательно ПОСЛЕ UseRouting
app.UseAuthentication();
```

Атрибуты `[EnableRateLimiting("api")]` хранятся в **метаданных endpoint**;
до `UseRouting()` endpoint ещё не выбран, и политика молча не применится
(останется только глобальный лимит). В проекте так и сделано — это одна из
ошибок, которую чаще всего допускают в ЛР 9.

Применение:

```csharp
[HttpPost("login")]
[EnableRateLimiting("auth")]     // AuthController
public async Task<IActionResult> Login(...) { ... }

[HttpGet]
[EnableRateLimiting("api")]      // CachedCurrencyController, DiagnosticsController
public IActionResult GetLatestRates() { ... }
```

Проверка:

```bash
for i in $(seq 1 10); do
  curl -s -o /dev/null -w "%{http_code}\n" -X POST http://localhost:5020/api/auth/login \
       -H "Content-Type: application/json" \
       -d '{"email":"admin@example.com","password":"wrong"}'
done
# 401 401 401 401 401 429 429 429 ...
```

Дополнительно Identity блокирует учётную запись после 5 неудач на 5 минут.

### Часть 8. Секреты в логах

Три места:

1. `LoggingMiddleware` маскирует query-параметры `password`, `token`, `secret`,
   `apikey`, `api_key`;
2. `DatabaseMigrationService` маскирует `Password=`/`Pwd=` в строке подключения
   перед записью в лог;
3. `/status/config` возвращает строку подключения **только** с `Password=***`
   (локальная функция `Sanitize`).

Заголовок `Authorization` не логируется вообще.

### Часть 9. Тесты

```bash
dotnet test CustomerOrderApi.Tests/CustomerOrderApi.Tests.csproj
```

| Файл | Что проверяет |
|---|---|
| `MessageSanitizerTests` | удаление `<script>`, `<iframe>`, `javascript:`, `onerror=`; сохранение обычного текста и `5 > 3 & 2 < 4`; обрезка; `IsSuspicious` |
| `TokenServiceTests` | claim'ы, срок действия, подпись другим ключом, короткий ключ |
| `ValidationTests` | Data Annotations моделей (email, сумма, длина пароля) |
| `CurrencyRatesCacheTests` | запись/чтение кэша, истечение по времени |

### Частые ошибки ЛР 9

| Симптом | Причина |
|---|---|
| Фильтр валидации не срабатывает | не отключён `SuppressModelStateInvalidFilter`, `[ApiController]` отвечает раньше |
| 429 приходит даже на первый запрос | политика привязана к `null`/`unknown` IP — все клиенты в одной партиции (учтите reverse proxy: нужен `UseForwardedHeaders`) |
| `[EnableRateLimiting]` игнорируется | `UseRateLimiter()` стоит до `UseRouting()` |
| `422`/`500` на кириллице в `search` | не декодируется URL — используйте `--data-urlencode` в curl |
| Санитайзер съедает математику | слишком агрессивный regex на `<`/`>` без проверки тегов |
| Пароль виден в логах | логируется тело запроса или строка подключения |
| CSRF-токен требуется на JSON-методах | ошибочно навешен `[ValidateAntiForgeryToken]` или `AutoValidateAntiforgeryToken` глобально |

---

## 9. Лабораторная работа № 10 — Docker и Docker Compose

**Цель:** упаковать приложение в образ (многоступенчатая сборка), поднять его
вместе с SQL Server одним файлом `docker-compose.yml`, проверить сохранность
данных в томе, опубликовать образ в Docker Hub.

**Результат:** `CustomerOrderApi/Dockerfile`, `docker-compose.yml`,
`.dockerignore`, `.env.example`; `docker compose up --build` поднимает API
(порт 5000) и SQL Server; данные переживают `down`/`up`.

### Шаг 1. Установить Docker

**Windows/macOS:** Docker Desktop, на Windows включить WSL 2 backend.

**Ubuntu:**

```bash
sudo apt update
sudo apt install docker.io docker-compose -y
sudo systemctl enable docker && sudo systemctl start docker

docker --version
docker compose version      # важна вторая команда (compose v2)
```

### Шаг 2. Зачем `.dockerignore`

Docker отправляет в контекст сборки **всё** содержимое каталога. Без
`.dockerignore` в контекст попадут `.git` (гигабайты), `bin/obj`,
`node_modules`, локальные `.env` с паролями. Файл
`.dockerignore` в корне:

```
**/.dockerignore
**/.env
**/.git
**/.gitignore
**/.vs
**/.vscode
**/.idea
**/bin
**/obj
**/artifacts
**/publish
**/docker-compose*.yml
**/Dockerfile*
**/*.db
**/*.sql
**/*.user
**/node_modules
**/CustomerOrderApi.Tests
**/HelloApp
**/ProductApi
```

`bin`/`obj` исключаются обязательно: локальные артефакты сборки с другой ОС
могут «перебить» сборку внутри контейнера. Тесты и соседние проекты не нужны —
образ собирается только из `CustomerOrderApi`.

### Шаг 3. Dockerfile: два этапа

`CustomerOrderApi/Dockerfile`:

```dockerfile
# ---------- Этап сборки ----------
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Сначала только файлы проектов — слой restore кэшируется
COPY Directory.Build.props ./
COPY CustomerOrderApi/CustomerOrderApi.csproj CustomerOrderApi/
RUN dotnet restore CustomerOrderApi/CustomerOrderApi.csproj

# Затем исходники и публикация
COPY CustomerOrderApi/ CustomerOrderApi/
WORKDIR /src/CustomerOrderApi
RUN dotnet publish CustomerOrderApi.csproj -c Release -o /app/publish /p:UseAppHost=false

# ---------- Этап запуска ----------
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app

ENV ASPNETCORE_URLS=http://+:8080 \
    DOTNET_RUNNING_IN_CONTAINER=true \
    ASPNETCORE_ENVIRONMENT=Production

# Безопасность: непривилегированный пользователь
RUN useradd --uid 10001 --user-group --no-log-init --create-home --shell /bin/false appuser \
    && chown -R appuser:appuser /app

COPY --from=build --chown=appuser:appuser /app/publish .

USER appuser

EXPOSE 8080
ENTRYPOINT ["dotnet", "CustomerOrderApi.dll"]
```

Разбор решений:

| Решение | Зачем |
|---|---|
| `sdk:8.0` только на этапе сборки | в итоговый образ не попадает компилятор (образ ~110 МБ вместо ~800 МБ) |
| `COPY *.csproj` + `RUN restore` до копирования кода | при изменении только `.cs` слой `restore` берётся из кэша — сборка за секунды |
| `UseAppHost=false` | не нужен native-launcher, достаточно `dotnet app.dll` |
| `ASPNETCORE_URLS=http://+:8080` | `+` = слушать все интерфейсы (не `localhost`, иначе снаружи не достучаться); 8080 — стандарт .NET 8 в контейнере |
| `useradd ... --shell /bin/false` | в образе `aspnet` нет `/usr/sbin/nologin`, `useradd` упал бы |
| `USER appuser` + `--chown` | процесс не работает от root |
| нет `HEALTHCHECK` | в образе `aspnet` нет `curl`/`wget` — проверять нечем; healthcheck делается на уровне compose |

### Шаг 4. `.env` и `.env.example`

Пароли и адреса — не в образе и не в `docker-compose.yml`, а в `.env`
(исключён из Git). Образец — `.env.example`:

```dotenv
ACCEPT_EULA=Y
SA_PASSWORD=YourStrong!Passw0rd
SQL_PORT=1433
DATABASE=CustomerOrderDb
API_PORT=5000

JWT_KEY=SuperSecretKeyForDevDontUseInProd12345
JWT_ISSUER=CustomerOrderApi
JWT_AUDIENCE=CustomerOrderApiClients

ADMIN_EMAIL=admin@example.com
ADMIN_PASSWORD=Admin123!

CURRENCY_REFRESH_SECONDS=300
```

```bash
cp .env.example .env      # и поменять пароль/JWT_KEY
```

Требования к паролю SA в SQL Server: минимум 8 символов и хотя бы три группы
из четырёх (заглавные, строчные, цифры, спецсимволы) — иначе контейнер
SQL Server не стартует.

### Шаг 5. `docker-compose.yml`

```yaml
services:

  sqlserver:
    image: mcr.microsoft.com/mssql/server:2022-latest
    container_name: customerorder-sqlserver
    environment:
      ACCEPT_EULA: ${ACCEPT_EULA:-Y}
      MSSQL_SA_PASSWORD: ${SA_PASSWORD:-YourStrong!Passw0rd}
      MSSQL_PID: Developer
    ports:
      - "127.0.0.1:${SQL_PORT:-1433}:1433"       # БД не торчит наружу
    volumes:
      - sqlserver-data:/var/opt/mssql             # данные переживают перезапуск
    networks: [app-network]
    healthcheck:
      test: ["CMD-SHELL", "/opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P \"$$MSSQL_SA_PASSWORD\" -C -Q 'SELECT 1' || exit 1"]
      interval: 10s
      timeout: 5s
      retries: 10
      start_period: 30s
    restart: unless-stopped

  api:
    build:
      context: .
      dockerfile: CustomerOrderApi/Dockerfile
    container_name: customerorder-api
    environment:
      ASPNETCORE_ENVIRONMENT: Development
      ASPNETCORE_URLS: http://+:8080
      ConnectionStrings__DefaultConnection: "Server=sqlserver;Database=${DATABASE:-CustomerOrderDb};User Id=sa;Password=${SA_PASSWORD:-YourStrong!Passw0rd};TrustServerCertificate=True;Encrypt=False"
      Jwt__Key: ${JWT_KEY:-SuperSecretKeyForDevDontUseInProd12345}
      Jwt__Issuer: ${JWT_ISSUER:-CustomerOrderApi}
      Jwt__Audience: ${JWT_AUDIENCE:-CustomerOrderApiClients}
      Admin__Email: ${ADMIN_EMAIL:-admin@example.com}
      Admin__Password: ${ADMIN_PASSWORD:-Admin123!}
      Currency__RefreshIntervalSeconds: ${CURRENCY_REFRESH_SECONDS:-300}
    ports:
      - "${API_PORT:-5000}:8080"
    depends_on:
      sqlserver:
        condition: service_healthy          # ждём не «запуск», а готовность
    networks: [app-network]
    restart: unless-stopped

networks:
  app-network:
    driver: bridge

volumes:
  sqlserver-data:
```

Три вещи, которые чаще всего ломают ЛР 10:

1. **`Server=sqlserver`**, а не `localhost`. Внутри сети compose контейнеры
   видят друг друга по именам сервисов; `localhost` внутри API — это сам API.
2. **`ConnectionStrings__DefaultConnection`** — двойное подчёркивание
   превращается в `ConnectionStrings:DefaultConnection`. Одинарное
   подчёркивание ключ не переопределит.
3. **`depends_on: condition: service_healthy`** — SQL Server отвечает на порт
   через 20–60 секунд, а не сразу. Без healthcheck API начнёт миграции раньше
   времени (спасает только `EnableRetryOnFailure` из ЛР 4, но это «костыль»).

Порт БД опубликован как `127.0.0.1:1433` — снаружи недоступен, только с
машины-хоста (для SSMS/Azure Data Studio при отладке).

### Шаг 6. Сборка и запуск

```bash
cp .env.example .env
docker compose up --build
```

Что происходит по шагам:

1. создаётся сеть `app-network` и том `sqlserver-data`;
2. скачивается образ SQL Server, контейнер стартует, проходит healthcheck;
3. собирается образ API (restore → publish → копирование в runtime-образ);
4. API стартует, `DatabaseMigrationService` применяет миграции,
   `IdentitySeeder` создаёт роли и администратора;
5. наружу публикуется `API_PORT` (по умолчанию 5000) → порт 8080 контейнера.

Проверка:

```bash
docker compose ps                    # оба сервиса Up (healthy / running)
docker compose logs -f api           # логи миграций и фонового сервиса

curl http://localhost:5000/status
curl http://localhost:5000/health
curl http://localhost:5000/api/customers
```

* Swagger: <http://localhost:5000/swagger>
* Чат: <http://localhost:5000/chat.html>

Остановка:

```bash
docker compose down        # контейнеры и сеть удалены, данные в томе остались
docker compose down -v     # вместе с томом (все данные БД удалены!)
```

### Шаг 7. Проверка сохранности данных (главное задание ЛР 10)

```bash
# 1) создаём клиента
curl -X POST http://localhost:5000/api/customers \
     -H "Content-Type: application/json" \
     -d '{"name":"Docker Тестов","email":"docker@example.com"}'

# 2) полностью перезапускаем
docker compose down
docker compose up -d

# 3) ждём ~30 секунд, проверяем
curl http://localhost:5000/api/customers       # клиент на месте
```

Данные лежат в `volume sqlserver-data` → `/var/opt/mssql` внутри контейнера.
Контейнер можно удалить — том останется и будет переиспользован.

Убедиться:

```bash
docker volume ls | grep sqlserver-data
docker volume inspect stcr_sqlserver-data      # имя = <каталог>_<том>
```

### Шаг 8. Публикация в Docker Hub

```bash
docker login

# имя образа, которое собирает compose, — <каталог>-api
docker images | grep api

docker tag stcr-api:latest <username>/customerorderapi:latest
docker push <username>/customerorderapi:latest
```

Запуск на другой машине (SQL Server — отдельно, например тоже compose):

```bash
docker pull <username>/customerorderapi:latest

docker run -d --name api -p 5000:8080 \
  -e ConnectionStrings__DefaultConnection="Server=<host>;Database=CustomerOrderDb2;User Id=sa;Password=...;TrustServerCertificate=True;Encrypt=False" \
  -e Jwt__Key="SuperSecretKeyForDevDontUseInProd12345" \
  -e Admin__Email="admin@example.com" -e Admin__Password="Admin123!" \
  <username>/customerorderapi:latest
```

> Если SQL Server живёт на хосте (а не в контейнере), из контейнера он
> доступен как `host.docker.internal` (Windows/macOS) — и в SQL Server
> Configuration Manager должен быть включён TCP/IP на 1433.

### Шаг 9. Рекомендации по безопасности (из отчёта)

1. Не запускать от root — `USER appuser` (сделано).
2. Минимальный базовый образ — `aspnet` вместо `sdk`; при желании
   `-alpine`/distroless.
3. Секреты — только через `.env`/Docker secrets/переменные окружения.
4. Не публиковать БД наружу — `127.0.0.1:1433`.
5. healthcheck + `depends_on: service_healthy` — корректный старт.
6. `read_only: true` + `tmpfs: [/tmp]`, если приложению не нужна запись на диск.
7. Лимиты ресурсов: `mem_limit`, `cpus` или `deploy.resources.limits`.
8. Сканирование образов: `docker scout cves`, регулярное обновление базы.
9. `restart: unless-stopped` и логи в stdout.
10. Короткоживущие JWT и HTTPS (TLS-терминация на nginx/traefik).

### Частые ошибки ЛР 10

| Симптом | Причина |
|---|---|
| `Cannot connect to the Docker daemon` | Docker не запущен / нет прав (добавьте пользователя в группу `docker`) |
| API не подключается к БД | `Server=localhost` вместо `Server=sqlserver` |
| Настройки из compose не применяются | один `_` вместо `__` в имени переменной |
| Контейнер SQL Server падает при старте | пароль SA не соответствует политике сложности |
| `sqlcmd: not found` в healthcheck | старая версия образа — путь `/opt/mssql-tools18/...` |
| API стартует раньше БД | нет `depends_on` с `condition: service_healthy` |
| `exec format error` | образ собран под другую платформу (`--platform linux/amd64`) |
| Порт занят | измените `API_PORT` в `.env` |
| Данные пропали после `down` | использован `down -v` |

---

## 10. Порядок выполнения и общий чек-лист

### Рекомендуемая последовательность

```
ЛР1  HelloApp                       — только `dotnet run`, ничего не требует
ЛР2  ProductApi                     — контроллеры, в памяти
ЛР3  CustomerOrderApi: маршруты + middleware
ЛР4  + SQL Server + EF Core + миграция
ЛР5  + Identity/JWT (контекст → IdentityDbContext, новая миграция)
ЛР6  + Swagger (уже был) и HttpClient на курсы
ЛР7  + BackgroundService и кэш
ЛР8  + ChatMessage, хаб, chat.html
ЛР9  + фильтры, rate limiting, antiforgery, санитизация
ЛР10 + Dockerfile, compose, .env
```

Каждая следующая работа **не переписывает**, а добавляет. Если проверять
после каждой — ошибка локализуется сразу, а не «где-то в 10 файлах».

### Чек-лист «всё работает» (по портам)

```bash
# ЛР1
curl http://localhost:5000/about

# ЛР2
curl "http://localhost:5010/api/products?page=1&pageSize=3"
curl -i http://localhost:5010/api/products/999          # 404

# ЛР3
curl -i http://localhost:5020/status                    # + X-Processing-Time-Ms
curl -i http://localhost:5020/api/customers/0           # 404 от min(1)

# ЛР4
curl http://localhost:5020/api/customers                # данные из БД
curl http://localhost:5020/api/orders/customer/1

# ЛР5
curl -i http://localhost:5020/api/secure/profile        # 401
TOKEN=$(curl -s -X POST http://localhost:5020/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"email":"admin@example.com","password":"Admin123!"}' | python -c "import sys,json;print(json.load(sys.stdin)['token'])")
curl -i http://localhost:5020/api/secure/profile -H "Authorization: Bearer $TOKEN"   # 200
curl -i http://localhost:5020/api/secure/adminonly -H "Authorization: Bearer $TOKEN" # 200

# ЛР6
curl http://localhost:5020/api/currency/USD
# + /swagger открывается, Authorize работает

# ЛР7
curl http://localhost:5020/api/cachedcurrency           # после первого цикла

# ЛР8
curl http://localhost:5020/api/chat/history -H "Authorization: Bearer $TOKEN"
# + chat.html в двух окнах

# ЛР9
curl "http://localhost:5020/api/customers/search?name=Иван"
curl -i http://localhost:5020/api/diagnostics/throw     # 500 + ProblemDetails
# 5 неудачных логинов → 429

# ЛР10
docker compose up --build
curl http://localhost:5000/health
docker compose down && docker compose up -d && curl http://localhost:5000/api/customers
```

### Если что-то не собирается

| Ошибка | Куда смотреть |
|---|---|
| `NU1101: Unable to find package` | версия пакета/доступ к nuget.org |
| `CS0246: type not found` | забыт `using` или пакет |
| `CS1061: no definition for ...` | версия пакета не та (например, API .NET 9 на .NET 8) |
| `InvalidOperationException: Unable to resolve service` | сервис не зарегистрирован в DI |
| `The ConnectionString property has not been initialized` | не задана `DefaultConnection` |
| `Pending model changes` | модель менялась без `dotnet ef migrations add` |

### Полезные команды

```bash
# сборка/запуск/тесты
dotnet build ModernServerDevelopment.sln
dotnet run --project CustomerOrderApi
dotnet test CustomerOrderApi.Tests/CustomerOrderApi.Tests.csproj

# миграции
dotnet ef migrations add <Name> --project CustomerOrderApi
dotnet ef database update --project CustomerOrderApi
dotnet ef migrations remove --project CustomerOrderApi
dotnet ef dbcontext info --project CustomerOrderApi

# Docker
docker compose up --build
docker compose logs -f api
docker compose exec sqlserver /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "$SA_PASSWORD" -C -Q "SELECT name FROM sys.databases"
docker compose down -v
```

## Панель быстрой сдачи рядом со Swagger

В режиме Development откройте `http://localhost:5020/swagger`. Над обычным
Swagger UI находятся вкладки ЛР №2–10. «Отправить» выполняет запрос и показывает
код и тело ответа; «В Swagger» выбирает описание API и заполняет параметры
операции для ручного запуска. Для ЛР №2 дополнительно запустите ProductApi на
`http://localhost:5010`. Используйте HTTP-адрес CustomerOrderApi: браузер не
разрешает запросы с HTTPS-страницы к HTTP-сервису. Эти адреса рассчитаны на
локальный запуск обоих приложений в одном браузере, не на удалённый Docker-хост.

На вкладке ЛР №5 можно войти с учебной учётной записью администратора
(стандартно `admin@example.com` / `Admin123!`). Полученный токен сохраняется в
`localStorage` под ключом `customerOrderApi.jwt` и используется также страницей
чата. Кнопка «Копировать Bearer» требует разрешения на буфер обмена. Не
используйте учебные пароль и настройки JWT в production. Запросы POST, PUT и
DELETE действительно меняют данные; повторное создание клиента с тем же email
может вернуть 409. Для запросов к базе нужен запущенный SQL Server и применённые
миграции, а валютный сервис зависит от внешней сети. Сама страница Swagger и
панель доступны только в Development.
