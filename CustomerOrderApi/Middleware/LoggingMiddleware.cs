namespace CustomerOrderApi.Middleware;

/// <summary>
/// Промежуточный компонент логирования запросов и ответов (ЛР № 3).
/// Важно: заголовок Authorization и пароли в логи не попадают,
/// а query-строка маскируется на потенциально конфиденциальные параметры (ЛР № 9).
/// </summary>
public class LoggingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<LoggingMiddleware> _logger;

    /// <summary>Создаёт middleware.</summary>
    public LoggingMiddleware(RequestDelegate next, ILogger<LoggingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    /// <summary>Пишет в лог сведения о входящем запросе и коде ответа.</summary>
    public async Task Invoke(HttpContext context)
    {
        var safePath = SanitizePath(context.Request.Path, context.Request.QueryString);
        _logger.LogInformation("[REQUEST] {Method} {Path}", context.Request.Method, safePath);

        await _next(context);

        _logger.LogInformation("[RESPONSE] {StatusCode} для {Method} {Path}",
            context.Response.StatusCode, context.Request.Method, safePath);
    }

    private static string SanitizePath(PathString path, QueryString query)
    {
        if (!query.HasValue)
        {
            return path.Value ?? "/";
        }

        // Маскируем значения параметров, которые могут содержать секреты.
        string[] sensitive = { "password", "token", "secret", "apikey", "api_key" };
        var pairs = query.Value!.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(pair =>
            {
                var parts = pair.Split('=', 2);
                var key = Uri.UnescapeDataString(parts[0]);
                return sensitive.Any(s => key.Contains(s, StringComparison.OrdinalIgnoreCase))
                    ? $"{key}=***"
                    : pair;
            });

        return $"{path}?{string.Join('&', pairs)}";
    }
}
