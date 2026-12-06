using System.Diagnostics;

namespace CustomerOrderApi.Middleware;

/// <summary>
/// Промежуточный компонент измерения времени обработки запроса (ЛР № 3).
/// Результат пишется в лог и добавляется в заголовок ответа X-Processing-Time-Ms.
/// </summary>
public class TimingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<TimingMiddleware> _logger;

    /// <summary>Создаёт middleware.</summary>
    public TimingMiddleware(RequestDelegate next, ILogger<TimingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    /// <summary>Замеряет время обработки запроса.</summary>
    public async Task Invoke(HttpContext context)
    {
        var watch = Stopwatch.StartNew();
        try
        {
            await _next(context);
        }
        finally
        {
            watch.Stop();
            _logger.LogInformation("[TIMING] {Path} обработан за {ElapsedMs} мс",
                context.Request.Path, watch.ElapsedMilliseconds);

            // Заголовки можно добавить только до отправки тела ответа.
            if (!context.Response.HasStarted)
            {
                context.Response.Headers["X-Processing-Time-Ms"] = watch.ElapsedMilliseconds.ToString();
            }
        }
    }
}
