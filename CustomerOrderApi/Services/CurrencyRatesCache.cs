using Microsoft.Extensions.Caching.Memory;

namespace CustomerOrderApi.Services;

/// <summary>
/// Типизированный доступ к кэшу курсов валют (ЛР № 7).
/// Используется и фоновым сервисом (запись), и контроллерами (чтение).
/// </summary>
public class CurrencyRatesCache
{
    /// <summary>Ключ кэша для курсов относительно USD.</summary>
    public const string DefaultCacheKey = "LatestRates";

    private readonly IMemoryCache _cache;

    /// <summary>Создаёт обёртку над IMemoryCache.</summary>
    public CurrencyRatesCache(IMemoryCache cache) => _cache = cache;

    /// <summary>Сохраняет курсы в кэш.</summary>
    public void Set(CurrencyRates rates, TimeSpan expiration, string cacheKey = DefaultCacheKey)
        => _cache.Set(cacheKey, rates, expiration);

    /// <summary>Пытается прочитать курсы из кэша.</summary>
    /// <param name="rates">Найденные курсы либо null.</param>
    /// <param name="cacheKey">Ключ кэша.</param>
    /// <returns>true, если данные есть в кэше.</returns>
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
