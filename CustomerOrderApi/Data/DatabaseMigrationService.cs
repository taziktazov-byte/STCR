using Microsoft.EntityFrameworkCore;

namespace CustomerOrderApi.Data;

/// <summary>
/// Фоновая служба применения миграций EF Core при старте приложения (ЛР № 4, № 10).
/// Выполняется в отдельном потоке, чтобы приложение не падало, если БД ещё не готова
/// (например, контейнер SQL Server в docker compose стартует дольше API).
/// </summary>
public class DatabaseMigrationService : BackgroundService
{
    private readonly IServiceProvider _services;
    private readonly IConfiguration _configuration;
    private readonly ILogger<DatabaseMigrationService> _logger;

    /// <summary>Создаёт службу миграций.</summary>
    public DatabaseMigrationService(
        IServiceProvider services,
        IConfiguration configuration,
        ILogger<DatabaseMigrationService> logger)
    {
        _services = services;
        _configuration = configuration;
        _logger = logger;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Небольшая задержка, чтобы Kestrel успел подняться.
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        const int maxAttempts = 10;
        for (var attempt = 1; attempt <= maxAttempts && !stoppingToken.IsCancellationRequested; attempt++)
        {
            try
            {
                using var scope = _services.CreateScope();
                var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

                _logger.LogInformation("Применение миграций БД (попытка {Attempt}/{Max})", attempt, maxAttempts);
                await context.Database.MigrateAsync(stoppingToken);

                _logger.LogInformation("Миграции применены успешно. Строка подключения: {Connection}",
                    Sanitize(context.Database.GetConnectionString()));

                // После миграций создаём роли и встроенного администратора (ЛР № 5).
                await IdentitySeeder.SeedAsync(_services, _configuration, _logger);
                return;
            }
            catch (Exception ex) when (attempt < maxAttempts)
            {
                _logger.LogWarning(ex, "Не удалось применить миграции (попытка {Attempt}/{Max}). Повтор через 5 секунд",
                    attempt, maxAttempts);
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Не удалось применить миграции к базе данных за {Max} попыток", maxAttempts);
            }
        }
    }

    /// <summary>Скрывает пароль в строке подключения перед записью в лог (ЛР № 9).</summary>
    private static string? Sanitize(string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return connectionString;
        }

        var builder = new System.Text.StringBuilder(connectionString.Length);
        foreach (var pair in connectionString.Split(';'))
        {
            var separator = pair.IndexOf('=');
            var key = separator > 0 ? pair[..separator].Trim() : string.Empty;

            if (key.Equals("Password", StringComparison.OrdinalIgnoreCase)
                || key.Equals("Pwd", StringComparison.OrdinalIgnoreCase))
            {
                builder.Append(key).Append("=***;");
            }
            else
            {
                builder.Append(pair).Append(';');
            }
        }

        return builder.ToString().TrimEnd(';');
    }
}
