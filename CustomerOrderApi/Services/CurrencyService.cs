using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace CustomerOrderApi.Services;

/// <summary>
/// Реализация сервиса курсов валют через HttpClient (ЛР № 6).
/// Все сетевые операции выполняются асинхронно (ЛР № 7).
/// </summary>
public class CurrencyService : ICurrencyService
{
    /// <summary>Имя именованного HttpClient, зарегистрированного в Program.cs.</summary>
    public const string HttpClientName = "CurrencyClient";

    private readonly HttpClient _httpClient;
    private readonly ILogger<CurrencyService> _logger;

    /// <summary>Создаёт сервис на основе фабрики HTTP-клиентов.</summary>
    public CurrencyService(IHttpClientFactory httpClientFactory, ILogger<CurrencyService> logger)
    {
        _httpClient = httpClientFactory.CreateClient(HttpClientName);
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<CurrencyRates> GetRatesAsync(string baseCurrency, CancellationToken cancellationToken = default)
    {
        baseCurrency = (baseCurrency ?? string.Empty).Trim().ToUpperInvariant();
        if (baseCurrency.Length != 3 || !baseCurrency.All(char.IsLetter))
        {
            throw new ArgumentException("Код валюты должен состоять из трёх букв, например USD.", nameof(baseCurrency));
        }

        // Относительный адрес объединяется с BaseAddress, заданным при регистрации HttpClient.
        var response = await _httpClient.GetFromJsonAsync<ExchangeRateApiResponse>(
            baseCurrency, cancellationToken);

        if (response?.Rates is null || response.Rates.Count == 0)
        {
            _logger.LogWarning("Внешний API вернул пустой набор курсов для {BaseCurrency}", baseCurrency);
            return new CurrencyRates(baseCurrency, new Dictionary<string, decimal>(), DateTime.UtcNow);
        }

        _logger.LogInformation("Получены курсы валют ({Count} шт.) для {BaseCurrency}",
            response.Rates.Count, baseCurrency);

        return new CurrencyRates(
            string.IsNullOrWhiteSpace(response.Base) ? baseCurrency : response.Base,
            response.Rates,
            DateTime.UtcNow);
    }

    /// <summary>
    /// DTO ответа публичного API https://api.exchangerate-api.com/v4/latest/{base}.
    /// </summary>
    public class ExchangeRateApiResponse
    {
        /// <summary>Базовая валюта.</summary>
        [JsonPropertyName("base")]
        public string Base { get; set; } = string.Empty;

        /// <summary>Дата обновления (строка формата yyyy-MM-dd).</summary>
        [JsonPropertyName("date")]
        public string? Date { get; set; }

        /// <summary>Курсы валют.</summary>
        [JsonPropertyName("rates")]
        public Dictionary<string, decimal>? Rates { get; set; }
    }
}
