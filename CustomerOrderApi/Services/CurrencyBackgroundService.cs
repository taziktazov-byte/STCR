using Microsoft.Extensions.Options;

namespace CustomerOrderApi.Services;

/// <summary>
/// Фоновый сервис периодического обновления курсов валют (ЛР № 7).
/// При старте приложения выполняет первый запрос, затем повторяет его
/// с заданным интервалом, сохраняя результат в IMemoryCache.
/// </summary>
public class CurrencyBackgroundService : BackgroundService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly CurrencyRatesCache _cache;
    private readonly ILogger<CurrencyBackgroundService> _logger;
    private readonly TimeSpan _interval;
    private readonly TimeSpan _cacheLifetime;

    /// <summary>
    /// Создаёт фоновый сервис.
    /// </summary>
    /// <param name="serviceProvider">Провайдер сервисов для создания scope.</param>
    /// <param name="cache">Кэш курсов валют.</param>
    /// <param name="logger">Логгер.</param>
    /// <param name="options">Настройки периодичности обновления (секция «Currency»).</param>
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

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("CurrencyBackgroundService запущен, интервал обновления: {Interval}", _interval);

        // Небольшая задержка, чтобы приложение успело завершить старт.
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // CurrencyService зарегистрирован как scoped — берём его из scope.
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

            try
            {
                await Task.Delay(_interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        _logger.LogInformation("CurrencyBackgroundService остановлен");
    }
}

/// <summary>Настройки фонового обновления курсов (секция «Currency»).</summary>
public class CurrencyWorkerOptions
{
    /// <summary>Интервал обновления в секундах (по умолчанию 300 = 5 минут).</summary>
    public int RefreshIntervalSeconds { get; set; } = 300;

    /// <summary>Базовый адрес внешнего API курсов.</summary>
    public string BaseUrl { get; set; } = "https://api.exchangerate-api.com/v4/latest/";

    /// <summary>Таймаут HTTP-запроса в секундах.</summary>
    public int TimeoutSeconds { get; set; } = 15;
}
