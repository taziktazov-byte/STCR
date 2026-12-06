# Лабораторная работа № 9

**Тема:** Защита от уязвимостей: CSRF, XSS, SQL-инъекции. Работа с Data Annotations и фильтрами.

**Проект:** [`CustomerOrderApi`](../CustomerOrderApi)

---

## 1. Постановка задачи

1. Защитить запросы к БД от SQL-инъекций.
2. Защитить клиент от XSS (экранирование пользовательских данных).
3. Показать подход к защите от CSRF.
4. Внедрить валидацию через Data Annotations.
5. Сделать глобальный фильтр проверки модели и фильтр обнаружения атак.
6. Обеспечить безопасную глобальную обработку ошибок.
7. Ограничить частоту запросов (rate limiting).
8. Исключить конфиденциальные данные из логов.

## 2. SQL-инъекции

EF Core при использовании LINQ и параметризованных запросов передаёт
пользовательский ввод как параметр, а не как часть SQL-текста.

`Controllers/CustomersController.cs`:

```csharp
/// <summary>
/// Безопасный поиск клиентов по имени.
/// </summary>
[HttpGet("search")]
[ProducesResponseType(typeof(IEnumerable<Customer>), StatusCodes.Status200OK)]
public async Task<IActionResult> Search(string name)
{
    if (string.IsNullOrWhiteSpace(name))
        return Ok(Array.Empty<Customer>());

    // EF Core транслирует Contains в параметризованный LIKE — инъекция невозможна.
    var customers = await _context.Customers
        .AsNoTracking()
        .Where(c => c.Name.Contains(name))
        .OrderBy(c => c.Name)
        .ToListAsync();

    return Ok(customers);
}
```

**Правила:**

* не собирать SQL конкатенацией строк;
* использовать LINQ или `FromSqlInterpolated`/`FromSql` с параметрами;
* если нужен «сырой» SQL — только с `SqlParameter`.

Проверка:

```bash
curl "http://localhost:5020/api/customers/search?name='; DROP TABLE Customers; --"
# 200 OK, пустой массив — строка воспринята как значение для поиска,
# таблица Customers осталась на месте.
```

## 3. XSS

API возвращает JSON, но данные чата отображаются в HTML-странице. Защита
реализована в три уровня:

### 3.1. Санитизация на сервере

`Services/MessageSanitizer.cs` удаляет опасные теги и схемы:

```csharp
result = BlockTagsRegex().Replace(result, string.Empty);   // <script>...</script>, <iframe> и т.п.
result = AnyTagRegex().Replace(result, string.Empty);      // любые оставшиеся теги
result = DangerousSchemeRegex().Replace(result, string.Empty); // javascript:, data:
result = InlineHandlerRegex().Replace(result, string.Empty);   // onerror=, onload= ...
```

Все сообщения хаба проходят через `Sanitize` перед сохранением и отправкой.

### 3.2. Безопасный вывод на клиенте

`wwwroot/chat.html` вставляет сообщения только через `textContent`
(а не `innerHTML`):

```javascript
function addMessage(kind, text, time) {
    const li = document.createElement("li");
    li.className = kind;

    if (time) { /* ... */ }

    // textContent — безопасный способ вставки: HTML из сообщения не исполняется
    li.appendChild(document.createTextNode(text));
    messagesList.appendChild(li);
}
```

### 3.3. Тесты

`CustomerOrderApi.Tests/MessageSanitizerTests.cs`:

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

## 4. CSRF

CSRF актуален для приложений на cookie-аутентификации. У нас API использует
JWT в заголовке `Authorization`, поэтому браузер не прикрепляет токен
автоматически — CSRF-атака не работает. Тем не менее в проекте приняты меры:

* все изменяющие данные методы защищены `[Authorize]` (только свой токен);
* в конвейер уже включены антифорджери-сервисы и middleware (`Program.cs`),

```csharp
builder.Services.AddAntiforgery(options => options.HeaderName = "X-CSRF-TOKEN");
// ...
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();
```

  поэтому при переходе на HTML-формы с cookie-аутентификацией достаточно
  пометить form-обработчики `[ValidateAntiForgeryToken]` (или `[RequireAntiforgeryToken]`),
  а клиент — отправлять токен в заголовке `X-CSRF-TOKEN`:

```csharp
[HttpPost]
[ValidateAntiForgeryToken]
public IActionResult Create([FromForm] SomeModel model) { ... }
```

`UseAntiforgery()` проверяет токен только для эндпоинтов с метаданными
антифорджери, поэтому на текущие JSON-эндпоинты он не влияет.

## 5. Валидация через Data Annotations

`Models/Customer.cs`:

```csharp
[Required(ErrorMessage = "Имя обязательно")]
[StringLength(100, ErrorMessage = "Имя не должно превышать 100 символов")]
public string Name { get; set; } = string.Empty;

[Required(ErrorMessage = "Email обязателен")]
[EmailAddress(ErrorMessage = "Некорректный email")]
[StringLength(150)]
public string Email { get; set; } = string.Empty;
```

`Models/Order.cs`:

```csharp
[Range(0.01, 100_000_000, ErrorMessage = "Сумма заказа должна быть положительной")]
public decimal Amount { get; set; }
```

`Models/AuthModels.cs`:

```csharp
public class RegisterRequest
{
    [Required, EmailAddress] public string Email { get; set; } = string.Empty;
    [Required, MinLength(6)] public string Password { get; set; } = string.Empty;
}
```

При неверных данных API возвращает `400 Bad Request` с `ValidationProblemDetails`:

```json
{
  "type": "https://tools.ietf.org/html/rfc7231#section-6.5.1",
  "title": "Некорректные входные данные",
  "status": 400,
  "instance": "/api/customers",
  "errors": {
    "Email": ["Некорректный email"],
    "Name": ["Имя обязательно"]
  }
}
```

## 6. Глобальные фильтры

### 6.1. Фильтр проверки ModelState

`Filters/ValidateModelAttribute.cs`:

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

Регистрация:

```csharp
builder.Services.AddControllers(options =>
{
    options.Filters.Add<ValidateModelAttribute>();
    options.Filters.Add<AttackDetectionFilter>();
})
.ConfigureApiBehaviorOptions(options =>
{
    options.SuppressModelStateInvalidFilter = true;   // заменён глобальным фильтром
});
```

### 6.2. Фильтр обнаружения атак

`Filters/AttackDetectionFilter.cs` рекурсивно обходит строковые поля модели
действия и ищет сигнатуры SQL-инъекций и XSS, логируя предупреждение:

```csharp
private static readonly Regex SuspiciousPattern = new(
    @"('|--|;|/\*|\*/|<\s*script|javascript:|onerror\s*=|drop\s+table|union\s+select|exec\s*\()",
    RegexOptions.IgnoreCase | RegexOptions.Compiled);

public void OnActionExecuting(ActionExecutingContext context)
{
    foreach (var argument in context.ActionArguments)
        foreach (var value in EnumerateStrings(argument.Value))
            if (SuspiciousPattern.IsMatch(value))
                _logger.LogWarning("Подозрительный ввод в действии {Action}: {Value}", ..., sanitized);
}
```

Вывод в логе:

```
warn: CustomerOrderApi.Filters.AttackDetectionFilter[0]
      Подозрительный ввод в действии CustomerOrderApi.Controllers.CustomersController.Create (Customer): '; DROP TABLE...
```

## 7. Глобальная обработка ошибок

В `Program.cs` первым в конвейере стоит `ErrorHandlingMiddleware` (ЛР № 3).
В `Development` клиент видит текст исключения, в `Production` — только
безопасное сообщение и `traceId`:

```csharp
detail = _environment.IsDevelopment() ? ex.Message : null,
traceId = context.TraceIdentifier
```

Проверка:

```bash
curl -i http://localhost:5020/api/diagnostics/throw
# HTTP/1.1 500
# {"type":"...","title":"Произошла ошибка при обработке запроса","status":500,"detail":null,"traceId":"0HN..."}
```

## 8. Ограничение частоты запросов

```csharp
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    // API: 60 запросов в минуту с одного IP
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

    // Аутентификация: 5 попыток за 10 секунд — защита от перебора пароля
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
});

app.UseRouting();
app.UseRateLimiter();   // после UseRouting — атрибуты [EnableRateLimiting] лежат в метаданных endpoint
app.UseAuthentication();
app.UseAuthorization();
```

Методы помечаются `[EnableRateLimiting("auth")]` (регистрация/вход),
`[EnableRateLimiting("api")]` (кэш курсов, диагностика).

Проверка перебора:

```bash
for i in $(seq 1 10); do
  curl -s -o /dev/null -w "%{http_code}\n" -X POST http://localhost:5020/api/auth/login \
       -H "Content-Type: application/json" \
       -d '{"email":"admin@example.com","password":"wrong"}'
done
# 401 401 401 401 401 429 429 ...
```

Дополнительно в Identity включена блокировка после 5 неудачных попыток на 5 минут.

## 9. Исключение конфиденциальных данных из логов

* `LoggingMiddleware` маскирует query-параметры `password`, `token`, `secret`, `apiKey`;
* `DatabaseMigrationService` маскирует `Password=`/`Pwd=` в строке подключения;
* эндпоинт `/status/config` показывает строку подключения только с `Password=***`;
* `AttackDetectionFilter` обрезает подозрительный ввод до 120 символов;
* JWT-события логируют email и роли, но **не** сам токен.

```csharp
static string? Sanitize(string? connectionString)
    => string.IsNullOrWhiteSpace(connectionString)
        ? connectionString
        : Regex.Replace(connectionString, "(?i)(password|pwd)\\s*=\\s*[^;]*", "$1=***");
```

## 10. Тесты

```bash
dotnet test CustomerOrderApi.Tests/CustomerOrderApi.Tests.csproj
```

Покрыто:

* `MessageSanitizerTests` — удаление `<script>`, `<iframe>`, `javascript:`, `onerror=`;
* `IsSuspicious` — детекция `1' OR '1'='1`, `'; DROP TABLE`, `<script>`;
* `ValidationTests` — Data Annotations моделей `Customer`, `Order`, `RegisterRequest`;
* `TokenServiceTests` — подпись и проверка JWT, отказ при чужом ключе.

## 11. Выводы

Комплексная защита строится в несколько эшелонов: параметризация запросов
исключает SQL-инъекции; серверная санитизация и `textContent` на клиенте
закрывают XSS; JWT + `[Authorize]` снимают классический CSRF; Data Annotations
и глобальные фильтры не дают некорректным данным попасть в бизнес-логику;
rate limiting и блокировка учётной записи ограничивают перебор; безопасная
обработка ошибок и маскирование логов не допускают утечек.
