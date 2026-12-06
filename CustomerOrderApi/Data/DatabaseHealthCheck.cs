using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace CustomerOrderApi.Data;

/// <summary>
/// Health-check базы данных (используется в docker compose / оркестраторах).
/// Возвращает Healthy, если контекст EF Core может выполнить простой запрос.
/// </summary>
public class DatabaseHealthCheck : IHealthCheck
{
    private readonly AppDbContext _context;

    /// <summary>Создаёт проверку с контекстом БД.</summary>
    public DatabaseHealthCheck(AppDbContext context) => _context = context;

    /// <inheritdoc />
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (await _context.Database.CanConnectAsync(cancellationToken))
            {
                return HealthCheckResult.Healthy("База данных доступна");
            }

            return HealthCheckResult.Unhealthy("База данных недоступна");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Ошибка подключения к базе данных", ex);
        }
    }
}
