using CustomerOrderApi.Services;
using Microsoft.Extensions.Caching.Memory;
using Xunit;

namespace CustomerOrderApi.Tests;

/// <summary>
/// Тесты кэша курсов валют (ЛР № 7).
/// </summary>
public class CurrencyRatesCacheTests : IDisposable
{
    private readonly MemoryCache _memoryCache = new(new MemoryCacheOptions());
    private readonly CurrencyRatesCache _cache;

    public CurrencyRatesCacheTests() => _cache = new CurrencyRatesCache(_memoryCache);

    [Fact]
    public void TryGet_EmptyCache_ReturnsFalse()
    {
        Assert.False(_cache.TryGet(out var rates));
        Assert.Null(rates);
    }

    [Fact]
    public void Set_ThenTryGet_ReturnsStoredValue()
    {
        var expected = new CurrencyRates(
            "USD",
            new Dictionary<string, decimal> { ["BYN"] = 3.27m, ["EUR"] = 0.92m },
            DateTime.UtcNow);

        _cache.Set(expected, TimeSpan.FromMinutes(5));

        Assert.True(_cache.TryGet(out var actual));
        Assert.NotNull(actual);
        Assert.Equal("USD", actual!.BaseCurrency);
        Assert.Equal(3.27m, actual.Rates["BYN"]);
    }

    [Fact]
    public async Task Entry_Expires_AfterConfiguredTime()
    {
        _cache.Set(new CurrencyRates("USD", new Dictionary<string, decimal>(), DateTime.UtcNow),
            TimeSpan.FromMilliseconds(100));

        await Task.Delay(300);

        Assert.False(_cache.TryGet(out _));
    }

    public void Dispose() => _memoryCache.Dispose();
}
