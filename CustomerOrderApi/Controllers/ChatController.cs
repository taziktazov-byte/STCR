using CustomerOrderApi.Data;
using CustomerOrderApi.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CustomerOrderApi.Controllers;

/// <summary>
/// REST-доступ к истории чата (ЛР № 8).
/// Основной обмен сообщениями идёт через SignalR (см. Hubs/ChatHub.cs),
/// а этот контроллер позволяет получить историю без подключения к хабу.
/// </summary>
[Authorize]
[ApiController]
[Route("api/[controller]")]
[Produces("application/json")]
public class ChatController : ControllerBase
{
    private readonly AppDbContext _db;

    /// <summary>Создаёт контроллер истории чата.</summary>
    public ChatController(AppDbContext db) => _db = db;

    /// <summary>Последние сообщения общего чата.</summary>
    /// <param name="take">Сколько сообщений вернуть (1–100).</param>
    [HttpGet("history")]
    [ProducesResponseType(typeof(IEnumerable<ChatMessage>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetGeneralHistory(int take = 50)
    {
        take = Math.Clamp(take, 1, 100);

        var messages = await _db.ChatMessages
            .Where(m => m.GroupName == null && m.ToUserId == null)
            .OrderByDescending(m => m.SentAt)
            .Take(take)
            .OrderBy(m => m.SentAt)
            .AsNoTracking()
            .ToListAsync();

        return Ok(messages);
    }

    /// <summary>История комнаты.</summary>
    /// <param name="group">Имя комнаты.</param>
    /// <param name="take">Сколько сообщений вернуть (1–100).</param>
    [HttpGet("group/{group}")]
    [ProducesResponseType(typeof(IEnumerable<ChatMessage>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetGroupHistory(string group, int take = 50)
    {
        take = Math.Clamp(take, 1, 100);

        var messages = await _db.ChatMessages
            .Where(m => m.GroupName == group)
            .OrderByDescending(m => m.SentAt)
            .Take(take)
            .OrderBy(m => m.SentAt)
            .AsNoTracking()
            .ToListAsync();

        return Ok(messages);
    }

    /// <summary>История приватной переписки текущего пользователя и указанного собеседника.</summary>
    /// <param name="with">Отображаемое имя собеседника.</param>
    /// <param name="take">Сколько сообщений вернуть (1–100).</param>
    [HttpGet("private/{with}")]
    [ProducesResponseType(typeof(IEnumerable<ChatMessage>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPrivateHistory(string with, int take = 50)
    {
        take = Math.Clamp(take, 1, 100);

        var currentUser = User.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value
                          ?? User.Identity?.Name
                          ?? string.Empty;

        var messages = await _db.ChatMessages
            .Where(m =>
                (m.FromUsername == currentUser && m.ToUsername == with) ||
                (m.FromUsername == with && m.ToUsername == currentUser))
            .OrderByDescending(m => m.SentAt)
            .Take(take)
            .OrderBy(m => m.SentAt)
            .AsNoTracking()
            .ToListAsync();

        return Ok(messages);
    }
}
