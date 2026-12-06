using System.ComponentModel.DataAnnotations;

namespace CustomerOrderApi.Models;

/// <summary>Запрос на регистрацию пользователя (ЛР № 5).</summary>
public class RegisterRequest
{
    /// <summary>Email — он же логин.</summary>
    [Required, EmailAddress]
    public string Email { get; set; } = string.Empty;

    /// <summary>Пароль (не менее 6 символов).</summary>
    [Required, MinLength(6)]
    public string Password { get; set; } = string.Empty;

    /// <summary>Желаемое отображаемое имя (необязательно).</summary>
    [StringLength(50)]
    public string? DisplayName { get; set; }
}

/// <summary>Запрос на вход пользователя (ЛР № 5).</summary>
public class LoginRequest
{
    /// <summary>Email пользователя.</summary>
    [Required, EmailAddress]
    public string Email { get; set; } = string.Empty;

    /// <summary>Пароль.</summary>
    [Required]
    public string Password { get; set; } = string.Empty;
}

/// <summary>Ответ на успешную аутентификацию.</summary>
public class AuthResponse
{
    /// <summary>JWT-токен.</summary>
    public string Token { get; set; } = string.Empty;

    /// <summary>Идентификатор пользователя.</summary>
    public string UserId { get; set; } = string.Empty;

    /// <summary>Email пользователя.</summary>
    public string Email { get; set; } = string.Empty;

    /// <summary>Роли пользователя.</summary>
    public IReadOnlyList<string> Roles { get; set; } = Array.Empty<string>();

    /// <summary>Срок действия токена (UTC).</summary>
    public DateTime ExpiresAtUtc { get; set; }
}
