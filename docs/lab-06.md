# Лабораторная работа № 6

**Тема:** Генерация и настройка Swagger-документации. Вызов внешнего API с помощью HttpClient.

**Проект:** [`CustomerOrderApi`](../CustomerOrderApi)

---

## 1. Постановка задачи

1. Подключить и настроить `Swashbuckle.AspNetCore`.
2. Описать API: название, версия, описание, контакты.
3. Включить отображение XML-комментариев.
4. Добавить авторизацию по JWT прямо в Swagger UI.
5. Реализовать вызов внешнего API (курсы валют) через `HttpClient`.

## 2. Подключение Swagger

```xml
<PackageReference Include="Swashbuckle.AspNetCore" Version="6.9.0" />
```

В `.csproj` включена генерация XML-документации:

```xml
<PropertyGroup>
  <GenerateDocumentationFile>true</GenerateDocumentationFile>
</PropertyGroup>
```

## 3. Настройка в `Program.cs`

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
    var xmlPath = Path.Combine(AppContext.BaseDirectory, "CustomerOrderApi.xml");
    if (File.Exists(xmlPath))
        options.IncludeXmlComments(xmlPath, includeControllerXmlComments: true);

    // Авторизация по Bearer-токену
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

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "Customer Order API v1");
        options.RoutePrefix = "swagger";
        options.DisplayRequestDuration();     // время выполнения запроса в UI
    });
}
```

Swagger UI доступен по адресу <http://localhost:5020/swagger>.

### XML-комментарии в контроллерах

```csharp
/// <summary>
/// Получить клиента по идентификатору.
/// </summary>
/// <param name="id">Идентификатор клиента (целое число, не меньше 1).</param>
/// <response code="200">Клиент найден.</response>
/// <response code="404">Клиент не найден.</response>
[HttpGet("{id:int:min(1)}")]
[ProducesResponseType(typeof(Customer), StatusCodes.Status200OK)]
[ProducesResponseType(StatusCodes.Status404NotFound)]
public async Task<IActionResult> GetById(int id) { ... }
```

Комментарии автоматически попадают в раздел описания метода и в список
возможных ответов.

## 4. Вызов внешнего API через HttpClient

Внешний сервис: `https://api.exchangerate-api.com/v4/latest/{BASE}`.

### Регистрация именованного клиента

```csharp
var currencyOptions = builder.Configuration.GetSection("Currency").Get<CurrencyWorkerOptions>()!;

builder.Services.AddHttpClient(CurrencyService.HttpClientName, client =>
{
    client.BaseAddress = new Uri(currencyOptions.BaseUrl);
    client.Timeout = TimeSpan.FromSeconds(currencyOptions.TimeoutSeconds);
    client.DefaultRequestHeaders.Add("Accept", "application/json");
    client.DefaultRequestHeaders.Add("User-Agent", "CustomerOrderApi/1.0 (student lab)");
});

builder.Services.AddScoped<ICurrencyService, CurrencyService>();
```

`appsettings.json`:

```json
{
  "Currency": {
    "RefreshIntervalSeconds": 300,
    "BaseUrl": "https://api.exchangerate-api.com/v4/latest/",
    "TimeoutSeconds": 15
  }
}
```

### Сервис

`Services/CurrencyService.cs`:

```csharp
public async Task<CurrencyRates> GetRatesAsync(string baseCurrency, CancellationToken cancellationToken = default)
{
    baseCurrency = baseCurrency.Trim().ToUpperInvariant();
    if (baseCurrency.Length != 3 || !baseCurrency.All(char.IsLetter))
        throw new ArgumentException("Код валюты должен состоять из трёх букв, например USD.");

    var response = await _httpClient.GetFromJsonAsync<ExchangeRateApiResponse>(baseCurrency, cancellationToken);

    return new CurrencyRates(
        response?.Base ?? baseCurrency,
        response?.Rates ?? new Dictionary<string, decimal>(),
        DateTime.UtcNow);
}
```

### Контроллер

`Controllers/CurrencyController.cs`:

```csharp
[HttpGet("{baseCurrency}")]
public async Task<IActionResult> GetRates(string baseCurrency, CancellationToken cancellationToken)
{
    if (baseCurrency.Length != 3 || !baseCurrency.All(char.IsLetter))
        return BadRequest(new { message = "Код валюты должен состоять из трёх букв, например USD" });

    try
    {
        var rates = await _currencyService.GetRatesAsync(baseCurrency, cancellationToken);
        return Ok(rates);
    }
    catch (HttpRequestException ex)
    {
        _logger.LogError(ex, "Ошибка обращения к внешнему API курсов валют");
        return StatusCode(502, new { message = "Внешний сервис курсов валют недоступен." });
    }
}
```

## 5. Проверка

```bash
curl http://localhost:5020/api/currency/USD
```

Пример ответа:

```json
{
  "baseCurrency": "USD",
  "rates": {
    "BYN": 3.27,
    "EUR": 0.92,
    "RUB": 92.5,
    "CNY": 7.24
  },
  "updatedAtUtc": "2025-12-06T10:15:00Z"
}
```

В Swagger UI:

1. Откройте `/swagger`;
2. Найдите `GET /api/currency/{baseCurrency}`;
3. Нажмите **Try it out**, введите `USD`, **Execute**;
4. Убедитесь, что в ответе пришёл JSON с курсами и кодом `200`.

Для защищённых методов предварительно нажмите **Authorize** и вставьте
`Bearer {токен}`, полученный в ЛР № 5.

## 6. Выводы

Swashbuckle автоматически строит OpenAPI-документ из контроллеров и
XML-комментариев, а Swagger UI позволяет тестировать API без Postman.
`IHttpClientFactory` решает проблему управления сокетами и позволяет
централизованно задавать базовый адрес, таймаут и заголовки для внешних
сервисов.
