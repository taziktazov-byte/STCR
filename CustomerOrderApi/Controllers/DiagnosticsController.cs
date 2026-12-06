using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;

namespace CustomerOrderApi.Controllers;

/// <summary>
/// Диагностические методы (ЛР № 3, № 9).
///   • /api/diagnostics/throw — намеренно выбрасывает исключение, чтобы показать работу
///     ErrorHandlingMiddleware и безопасный ProblemDetails;
///   • /api/diagnostics/info — сведения о среде и зарегистрированных конечных точках.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Produces("application/json")]
public class DiagnosticsController : ControllerBase
{
    private readonly ILogger<DiagnosticsController> _logger;

    /// <summary>Создаёт контроллер.</summary>
    public DiagnosticsController(ILogger<DiagnosticsController> logger) => _logger = logger;

    /// <summary>Выбросить тестовое исключение (демонстрация обработки ошибок).</summary>
    /// <response code="500">Всегда возвращает безопасный ProblemDetails.</response>
    [HttpGet("throw")]
    [EnableRateLimiting("api")]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public IActionResult Throw()
    {
        _logger.LogWarning("Вызвано тестовое исключение через /api/diagnostics/throw");
        throw new InvalidOperationException("Тестовое исключение для проверки ErrorHandlingMiddleware");
    }

    /// <summary>Информация о приложении: среда, версия, количество маршрутов.</summary>
    [HttpGet("info")]
    public IActionResult Info([FromServices] EndpointDataSource endpoints)
    {
        return Ok(new
        {
            application = "CustomerOrderApi",
            environment = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? "Production",
            framework = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
            utcNow = DateTime.UtcNow,
            routes = endpoints.Endpoints
                .OfType<RouteEndpoint>()
                .Select(e => e.RoutePattern.RawText)
                .Where(r => r is not null)
                .Distinct()
                .OrderBy(r => r)
        });
    }
}
