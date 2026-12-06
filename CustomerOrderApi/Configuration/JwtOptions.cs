namespace CustomerOrderApi.Configuration;

/// <summary>
/// Настройки JWT-аутентификации (секция "Jwt" в appsettings.json), ЛР № 5.
/// </summary>
public class JwtOptions
{
    /// <summary>Имя секции конфигурации.</summary>
    public const string SectionName = "Jwt";

    /// <summary>Секретный ключ подписи токена (не менее 32 символов).</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>Издатель токена (iss).</summary>
    public string Issuer { get; set; } = "CustomerOrderApi";

    /// <summary>Целевая аудитория токена (aud).</summary>
    public string Audience { get; set; } = "CustomerOrderApiClients";

    /// <summary>Время жизни токена в минутах.</summary>
    public int ExpiresInMinutes { get; set; } = 60;
}
