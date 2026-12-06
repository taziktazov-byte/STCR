namespace CustomerOrderApi.Services;

/// <summary>
/// Сервис получения курсов валют из внешнего API (ЛР № 6–7).
/// </summary>
public interface ICurrencyService
{
    /// <summary>
    /// Асинхронно получает курсы валют относительно базовой валюты.
    /// </summary>
    /// <param name="baseCurrency">Код базовой валюты (например, USD).</param>
    /// <param name="cancellationToken">Токен отмены.</param>
    /// <returns>Словарь «код валюты → курс» и дата обновления на стороне провайдера.</returns>
    Task<CurrencyRates> GetRatesAsync(string baseCurrency, CancellationToken cancellationToken = default);
}

/// <summary>Результат запроса курсов валют.</summary>
/// <param name="BaseCurrency">Базовая валюта.</param>
/// <param name="Rates">Курсы валют.</param>
/// <param name="UpdatedAtUtc">Момент получения данных (UTC).</param>
public record CurrencyRates(string BaseCurrency, IReadOnlyDictionary<string, decimal> Rates, DateTime UpdatedAtUtc);
