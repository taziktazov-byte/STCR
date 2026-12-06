using System.Net;
using System.Text.Json;

namespace CustomerOrderApi.Middleware;

/// <summary>
/// Промежуточный компонент централизованной обработки исключений (ЛР № 3).
/// Перехватывает исключения всех следующих звеньев конвейера и возвращает
/// клиенту безопасный JSON без стектрейса (ЛР № 9).
/// </summary>
public class ErrorHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ErrorHandlingMiddleware> _logger;
    private readonly IHostEnvironment _environment;

    /// <summary>Создаёт middleware.</summary>
    public ErrorHandlingMiddleware(
        RequestDelegate next,
        ILogger<ErrorHandlingMiddleware> logger,
        IHostEnvironment environment)
    {
        _next = next;
        _logger = logger;
        _environment = environment;
    }

    /// <summary>Обрабатывает запрос, перехватывая исключения.</summary>
    public async Task Invoke(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Необработанное исключение при обработке {Method} {Path}",
                context.Request.Method, context.Request.Path);

            context.Response.StatusCode = (int)HttpStatusCode.InternalServerError;
            context.Response.ContentType = "application/problem+json";

            var problem = new
            {
                type = "https://tools.ietf.org/html/rfc7231#section-6.6.1",
                title = "Произошла ошибка при обработке запроса",
                status = 500,
                // Detail показываем только в режиме разработки — в production клиент
                // не должен получать внутреннюю информацию (ЛР № 9).
                detail = _environment.IsDevelopment() ? ex.Message : null,
                traceId = context.TraceIdentifier
            };

            await context.Response.WriteAsync(JsonSerializer.Serialize(problem));
        }
    }
}
