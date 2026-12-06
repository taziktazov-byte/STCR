using Microsoft.AspNetCore.Identity;

namespace CustomerOrderApi.Data;

/// <summary>
/// Создание ролей и встроенного администратора при первом запуске (ЛР № 5).
/// </summary>
public static class IdentitySeeder
{
    /// <summary>Роли, используемые приложением.</summary>
    public static readonly string[] Roles = { "Admin", "User" };

    /// <summary>Email встроенного администратора по умолчанию.</summary>
    public const string DefaultAdminEmail = "admin@example.com";

    /// <summary>Пароль встроенного администратора по умолчанию (переопределяется конфигурацией).</summary>
    public const string DefaultAdminPassword = "Admin123!";

    /// <summary>
    /// Создаёт роли Admin/User и пользователя-администратора, если их ещё нет.
    /// Значения можно переопределить секцией «Admin» в appsettings или переменными окружения
    /// Admin__Email / Admin__Password.
    /// </summary>
    public static async Task SeedAsync(IServiceProvider services, IConfiguration configuration, ILogger logger)
    {
        using var scope = services.CreateScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();

        foreach (var role in Roles)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                var result = await roleManager.CreateAsync(new IdentityRole(role));
                logger.LogInformation("Создана роль {Role}: {Succeeded}", role, result.Succeeded);
            }
        }

        var adminEmail = configuration["Admin:Email"] ?? DefaultAdminEmail;
        var adminPassword = configuration["Admin:Password"] ?? DefaultAdminPassword;

        var admin = await userManager.FindByEmailAsync(adminEmail);
        if (admin is null)
        {
            admin = new IdentityUser
            {
                UserName = adminEmail,
                Email = adminEmail,
                EmailConfirmed = true
            };

            var createResult = await userManager.CreateAsync(admin, adminPassword);
            if (!createResult.Succeeded)
            {
                logger.LogWarning("Не удалось создать администратора: {Errors}",
                    string.Join("; ", createResult.Errors.Select(e => e.Description)));
                return;
            }

            logger.LogInformation("Создан администратор {Email}", adminEmail);
        }

        if (!await userManager.IsInRoleAsync(admin, "Admin"))
        {
            await userManager.AddToRoleAsync(admin, "Admin");
            logger.LogInformation("Пользователю {Email} назначена роль Admin", adminEmail);
        }
    }
}
