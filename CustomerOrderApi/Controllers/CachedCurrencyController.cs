using CustomerOrderApi.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CustomerOrderApi.Controllers;

/// <summary>
/// Курсы валют из кэша, который заполняет CurrencyBackgroundService (ЛР № 7).
/// Ответ отдаётся без обращения к внешнему API.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Produces("application/json")]
public class CachedCurrencyController : ControllerBase
{
    private readonly CurrencyRatesCache _cache;

    /// <summary>Создаёт контроллер.</summary>
    public CachedCurrencyController(CurrencyRatesCache cache) => _cache = cache;

    /// <summary>Получить последние курсы валют из кэша.</summary>
    /// <response code="200">Данные из кэша.</response>
    /// <response code="404">Фоновый сервис ещё не успел загрузить данные.</response>
    [HttpGet]
    [EnableRateLimiting("api")]
    [ProducesResponseType(typeof(CurrencyRates), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult GetLatestRates()
    {
        if (_cache.TryGet(out var rates))
        {
            return Ok(rates);
        }

        return NotFound(new { message = "Данные о курсах валют ещё не загружены" });
    }
}
