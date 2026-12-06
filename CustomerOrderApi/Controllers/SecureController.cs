using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CustomerOrderApi.Controllers;

/// <summary>
/// Защищённые маршруты (ЛР № 5). Демонстрирует [Authorize] и [Authorize(Roles = "Admin")].
/// </summary>
[Authorize]
[ApiController]
[Route("api/[controller]")]
[Produces("application/json")]
public class SecureController : ControllerBase
{
    /// <summary>Профиль текущего пользователя — доступен любому авторизованному.</summary>
    [HttpGet("profile")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public IActionResult Profile()
    {
        return Ok(new
        {
            userId = User.FindFirstValue(ClaimTypes.NameIdentifier),
            email = User.FindFirstValue(ClaimTypes.Email),
            userName = User.Identity?.Name,
            roles = User.FindAll(ClaimTypes.Role).Select(c => c.Value),
            isAuthenticated = User.Identity?.IsAuthenticated ?? false
        });
    }

    /// <summary>Метод, доступный только администратору.</summary>
    [Authorize(Roles = "Admin")]
    [HttpGet("adminonly")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public IActionResult AdminOnly()
    {
        return Ok(new { message = "Only Admins can access this endpoint" });
    }

    /// <summary>Метод, доступный только пользователям с ролью User.</summary>
    [Authorize(Roles = "User")]
    [HttpGet("useronly")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public IActionResult UserOnly()
    {
        return Ok(new { message = "Only Users can access this endpoint" });
    }
}
