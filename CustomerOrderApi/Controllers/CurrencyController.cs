using CustomerOrderApi.Services;
using Microsoft.AspNetCore.Mvc;

namespace CustomerOrderApi.Controllers;

/// <summary>
/// Курсы валют из внешнего API через HttpClient (ЛР № 6).
/// Асинхронная обработка запроса (ЛР № 7).
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Produces("application/json")]
public class CurrencyController : ControllerBase
{
    private readonly ICurrencyService _currencyService;
    private readonly ILogger<CurrencyController> _logger;

    /// <summary>Создаёт контроллер.</summary>
    public CurrencyController(ICurrencyService currencyService, ILogger<CurrencyController> logger)
    {
        _currencyService = currencyService;
        _logger = logger;
    }

    /// <summary>
    /// Получить список курсов валют относительно заданной валюты.
    /// </summary>
    /// <param name="baseCurrency">Трёхбуквенный код валюты, например USD или EUR.</param>
    /// <response code="200">Курсы валют.</response>
    /// <response code="400">Некорректный код валюты.</response>
    /// <response code="502">Внешний API недоступен.</response>
    [HttpGet("{baseCurrency}")]
    [ProducesResponseType(typeof(CurrencyRates), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status502BadGateway)]
    public async Task<IActionResult> GetRates(string baseCurrency, CancellationToken cancellationToken)
    {
        if (baseCurrency.Length != 3 || !baseCurrency.All(char.IsLetter))
        {
            return BadRequest(new { message = "Код валюты должен состоять из трёх букв, например USD" });
        }

        try
        {
            var rates = await _currencyService.GetRatesAsync(baseCurrency, cancellationToken);
            return Ok(rates);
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
            return StatusCode(StatusCodes.Status504GatewayTimeout, new
            {
                message = "Внешний сервис курсов валют не ответил вовремя."
            });
        }
    }
}
