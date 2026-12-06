# Лабораторная работа № 7

**Тема:** Асинхронная работа с API и реализация фонового сервиса через BackgroundService.

**Проект:** [`CustomerOrderApi`](../CustomerOrderApi)

---

## 1. Постановка задачи

1. Убедиться, что сетевые операции с внешним API выполняются асинхронно (`async`/`await`).
2. Сделать контроллер асинхронным.
3. Реализовать фоновый сервис на `BackgroundService`, который периодически
   загружает курсы валют и сохраняет их в кэш `IMemoryCache`.
4. Зарегистрировать сервис в DI.
5. Добавить контроллер чтения курсов из кэша.

## 2. Асинхронный сервис и контроллер

`Services/CurrencyService.cs` — весь путь до внешнего API асинхронный:

```csharp
public async Task<CurrencyRates> GetRatesAsync(string baseCurrency, CancellationToken cancellationToken = default)
{
    var response = await _httpClient.GetFromJsonAsync<ExchangeRateApiResponse>(baseCurrency, cancellationToken);
    ...
}
```

`Controllers/CurrencyController.cs` — `async Task<IActionResult>` и `await`:

```csharp
[HttpGet("{baseCurrency}")]
public async Task<IActionResult> GetRates(string baseCurrency, CancellationToken cancellationToken)
{
    var rates = await _currencyService.GetRatesAsync(baseCurrency, cancellationToken);
    return Ok(rates);
}
```

Пока ожидается ответ внешнего сервиса, поток освобождается и может обслуживать
другие запросы — это повышает пропускную способность сервера.

## 3. Кэш курсов

`Services/CurrencyRatesCache.cs` — тонкая обёртка над `IMemoryCache`,
чтобы одинаково работать и фоновому сервису, и контроллерам:

```csharp
public class CurrencyRatesCache
{
    public const string DefaultCacheKey = "LatestRates";
    private readonly IMemoryCache _cache;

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

## 4. Фоновый сервис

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
        _cacheLifetime = TimeSpan.FromTicks(Math.Max(_interval.Ticks * 2, TimeSpan.FromMinutes(10).Ticks));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);   // дать приложению стартовать

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _serviceProvider.CreateScope();
                var currencyService = scope.ServiceProvider.GetRequiredService<ICurrencyService>();

                var rates = await currencyService.GetRatesAsync("USD", stoppingToken);
                if (rates.Rates.Count > 0)
                {
                    _cache.Set(rates, _cacheLifetime);
                    _logger.LogInformation("Курсы валют обновлены: {time}, записей: {Count}",
                        DateTimeOffset.Now, rates.Rates.Count);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Ошибка при обновлении курсов валют");
            }

            await Task.Delay(_interval, stoppingToken);
        }
    }
}
```

Ключевые моменты:

* `BackgroundService` создаёт scope для scoped-сервисов (`ICurrencyService`);
* `Task.Delay(_interval, stoppingToken)` задаёт интервал между обновлениями;
* исключения логируются, но не останавливают цикл;
* первый запрос выполняется сразу после старта — данные в кэше появляются
  через пару секунд.

Настройки (`appsettings.json`):

```json
{
  "Currency": {
    "RefreshIntervalSeconds": 300,
    "BaseUrl": "https://api.exchangerate-api.com/v4/latest/",
    "TimeoutSeconds": 15
  }
}
```

Для теста интервал уменьшен до 60 секунд в `appsettings.Development.json`.

## 5. Регистрация

```csharp
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<CurrencyRatesCache>();
builder.Services.AddHostedService<CurrencyBackgroundService>();
```

## 6. Контроллер кэша

`Controllers/CachedCurrencyController.cs`:

```csharp
[HttpGet]
public IActionResult GetLatestRates()
{
    if (_cache.TryGet(out var rates))
        return Ok(rates);

    return NotFound(new { message = "Данные о курсах валют ещё не загружены" });
}
```

`GET /api/cachedcurrency` не обращается к внешнему API — он отдаёт данные из
памяти, полученные фоновым сервисом.

## 7. Проверка

```bash
dotnet run --project CustomerOrderApi
```

1. Сразу после запуска (в первые ~2 секунды):

```bash
curl -i http://localhost:5020/api/cachedcurrency
# HTTP/1.1 404
# {"message":"Данные о курсах валют ещё не загружены"}
```

2. Через несколько секунд, после первого цикла фонового сервиса:

```bash
curl http://localhost:5020/api/cachedcurrency
# {"baseCurrency":"USD","rates":{...},"updatedAtUtc":"..."}
```

3. В консоли приложения:

```
info: CurrencyBackgroundService[0]
      CurrencyBackgroundService запущен, интервал обновления: 00:01:00
info: CurrencyService[0]
      Получены курсы валют (161 шт.) для USD
info: CurrencyBackgroundService[0]
      Курсы валют обновлены: 06.12.2025 18:40:12 +03:00, записей: 161
```

4. Повторный вызов `/api/cachedcurrency` возвращает те же данные мгновенно —
   без сетевого запроса.

## 8. Выводы

Асинхронный код освобождает поток на время ожидания сети/БД, а
`BackgroundService` позволяет выполнять периодическую работу (обновление
котировок) независимо от HTTP-запросов. Кэш в памяти обеспечивает быструю
отдачу «горячих» данных и снижает нагрузку на внешний сервис.
