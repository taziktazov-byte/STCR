using System.Security.Claims;
using Microsoft.AspNetCore.Identity;

namespace CustomerOrderApi.Services;

/// <summary>Сервис создания JWT-токенов (ЛР № 5).</summary>
public interface ITokenService
{
    /// <summary>
    /// Создаёт JWT для пользователя с указанными ролями.
    /// </summary>
    /// <param name="user">Пользователь Identity.</param>
    /// <param name="roles">Роли пользователя.</param>
    /// <returns>Строка токена и момент истечения срока действия (UTC).</returns>
    (string Token, DateTime ExpiresAtUtc) CreateToken(IdentityUser user, IEnumerable<string> roles);

    /// <summary>Создаёт claims principal из JWT-токена (используется в тестах и для отладки).</summary>
    ClaimsPrincipal? ValidateToken(string token);
}
