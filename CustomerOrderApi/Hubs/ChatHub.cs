using CustomerOrderApi.Data;
using CustomerOrderApi.Models;
using CustomerOrderApi.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace CustomerOrderApi.Hubs;

/// <summary>
/// Хаб чата (ЛР № 8). Поддерживает:
///   • общий канал (Broadcast) — SendMessageToAll;
///   • приватную переписку с администратором — SendMessageToAdmin;
///   • приватные сообщения конкретному пользователю — SendPrivateMessage;
///   • комнаты (группы) — JoinGroup / LeaveGroup / SendMessageToGroup;
///   • историю сообщений из БД и оповещения о входе/выходе.
/// Доступ ограничен атрибутом [Authorize] (JWT передаётся через accessTokenFactory).
/// </summary>
[Authorize]
public class ChatHub : Hub
{
    /// <summary>Имя администратора по умолчанию (совпадает с email встроенного админа).</summary>
    public const string AdminUserName = "admin@example.com";

    private readonly ChatConnectionRegistry _registry;
    private readonly AppDbContext _db;
    private readonly IMessageSanitizer _sanitizer;
    private readonly ILogger<ChatHub> _logger;

    /// <summary>Создаёт хаб с сервисами через DI.</summary>
    public ChatHub(
        ChatConnectionRegistry registry,
        AppDbContext db,
        IMessageSanitizer sanitizer,
        ILogger<ChatHub> logger)
    {
        _registry = registry;
        _db = db;
        _sanitizer = sanitizer;
        _logger = logger;
    }

    /// <summary>
    /// Регистрация отображаемого имени сразу после подключения.
    /// Если имя не передано, используется email из JWT.
    /// </summary>
    /// <param name="username">Отображаемое имя пользователя.</param>
    public async Task Register(string? username)
    {
        var fallback = Context.User?.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value
                       ?? Context.User?.Identity?.Name
                       ?? "Guest";

        var displayName = string.IsNullOrWhiteSpace(username)
            ? fallback
            : _sanitizer.Sanitize(username, 60);

        if (string.IsNullOrWhiteSpace(displayName))
        {
            displayName = fallback;
        }

        var roles = Context.User?.FindAll(System.Security.Claims.ClaimTypes.Role)
            .Select(c => c.Value)
            .ToArray() ?? Array.Empty<string>();

        var userId = Context.UserIdentifier ?? "anonymous";
        _registry.Register(Context.ConnectionId, displayName, userId, roles);

        await Clients.Caller.SendAsync("Registered", displayName);
        await Clients.All.SendAsync("ReceiveSystemMessage", $"{displayName} подключился");

        // Последние 20 сообщений общего чата.
        var history = await _db.ChatMessages
            .Where(m => m.GroupName == null && m.ToUserId == null)
            .OrderByDescending(m => m.SentAt)
            .Take(20)
            .OrderBy(m => m.SentAt)
            .AsNoTracking()
            .ToListAsync();

        await Clients.Caller.SendAsync("LoadHistory", history);

        _logger.LogInformation("Пользователь {User} зарегистрирован в чате ({ConnectionId})",
            displayName, Context.ConnectionId);
    }

    /// <summary>Отправить сообщение в общий чат.</summary>
    public async Task SendMessageToAll(string message)
    {
        var user = RequireRegistered();
        var text = _sanitizer.Sanitize(message);
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        var entity = new ChatMessage
        {
            ClientMessageId = Guid.NewGuid(),
            FromUserId = user.UserId,
            FromUsername = user.Username,
            Text = text,
            SentAt = DateTime.UtcNow
        };

        _db.ChatMessages.Add(entity);
        await _db.SaveChangesAsync();

        await Clients.All.SendAsync("ReceiveMessage", user.Username, entity.Text, entity.SentAt);
    }

    /// <summary>Отправить приватное сообщение администратору.</summary>
    public async Task SendMessageToAdmin(string message)
    {
        var user = RequireRegistered();
        await SendPrivateAsync(user, AdminUserName, AdminUserName, message);
    }

    /// <summary>Отправить приватное сообщение конкретному пользователю по его отображаемому имени.</summary>
    public async Task SendPrivateMessage(string toUsername, string message)
    {
        var user = RequireRegistered();
        var target = _sanitizer.Sanitize(toUsername, 60);
        if (string.IsNullOrWhiteSpace(target))
        {
            await Clients.Caller.SendAsync("ReceiveSystemMessage", "Не указан получатель сообщения");
            return;
        }

        await SendPrivateAsync(user, target, target, message);
    }

    /// <summary>Присоединиться к комнате (группе).</summary>
    public async Task JoinGroup(string groupName)
    {
        var user = RequireRegistered();
        var group = NormalizeGroupName(groupName);
        if (group is null)
        {
            return;
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, group);

        var history = await _db.ChatMessages
            .Where(m => m.GroupName == group)
            .OrderByDescending(m => m.SentAt)
            .Take(20)
            .OrderBy(m => m.SentAt)
            .AsNoTracking()
            .ToListAsync();

        await Clients.Caller.SendAsync("LoadHistory", history);
        await Clients.Group(group).SendAsync("ReceiveSystemMessage",
            $"{user.Username} присоединился к комнате {group}");
    }

    /// <summary>Покинуть комнату.</summary>
    public async Task LeaveGroup(string groupName)
    {
        var user = RequireRegistered();
        var group = NormalizeGroupName(groupName);
        if (group is null)
        {
            return;
        }

        await Groups.RemoveFromGroupAsync(Context.ConnectionId, group);
        await Clients.Group(group).SendAsync("ReceiveSystemMessage",
            $"{user.Username} покинул комнату {group}");
    }

    /// <summary>Отправить сообщение в комнату.</summary>
    public async Task SendMessageToGroup(string groupName, string message)
    {
        var user = RequireRegistered();
        var group = NormalizeGroupName(groupName);
        var text = _sanitizer.Sanitize(message);
        if (group is null || string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        var entity = new ChatMessage
        {
            ClientMessageId = Guid.NewGuid(),
            FromUserId = user.UserId,
            FromUsername = user.Username,
            GroupName = group,
            Text = text,
            SentAt = DateTime.UtcNow
        };

        _db.ChatMessages.Add(entity);
        await _db.SaveChangesAsync();

        await Clients.Group(group).SendAsync("ReceiveMessage", user.Username, entity.Text, entity.SentAt);
    }

    /// <summary>Список пользователей онлайн (для выбора получателя приватного сообщения).</summary>
    public Task<Dictionary<string, int>> GetOnlineUsers()
        => Task.FromResult(_registry.GetOnlineUsers().ToDictionary(pair => pair.Key, pair => pair.Value));

    /// <summary>Обработка отключения: уведомление остальных участников.</summary>
    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var user = _registry.Remove(Context.ConnectionId);
        if (user is not null && _registry.GetConnections(user.Username).Count == 0)
        {
            await Clients.All.SendAsync("ReceiveSystemMessage", $"{user.Username} отключился");
        }

        await base.OnDisconnectedAsync(exception);
    }

    // -----------------------------------------------------------------------
    // Вспомогательные методы
    // -----------------------------------------------------------------------
    private ChatUser RequireRegistered()
        => _registry.FindByConnection(Context.ConnectionId)
           ?? throw new HubException("Сначала вызовите Register с отображаемым именем");

    private async Task SendPrivateAsync(ChatUser from, string toUsername, string toUserId, string message)
    {
        var text = _sanitizer.Sanitize(message);
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        var entity = new ChatMessage
        {
            ClientMessageId = Guid.NewGuid(),
            FromUserId = from.UserId,
            FromUsername = from.Username,
            ToUserId = toUserId,
            ToUsername = toUsername,
            Text = text,
            SentAt = DateTime.UtcNow
        };

        _db.ChatMessages.Add(entity);
        await _db.SaveChangesAsync();

        var connections = _registry.GetConnections(toUsername);
        foreach (var connectionId in connections)
        {
            await Clients.Client(connectionId).SendAsync(
                "ReceivePrivateMessage", from.Username, entity.Text, entity.SentAt);
        }

        // Копия отправителю, чтобы он видел собственное сообщение в UI.
        await Clients.Caller.SendAsync("PrivateMessageSent", toUsername, entity.Text, entity.SentAt);

        if (connections.Count == 0)
        {
            _logger.LogInformation("Сообщение для {To} сохранено, но получатель офлайн", toUsername);
        }
    }

    private string? NormalizeGroupName(string groupName)
    {
        var group = _sanitizer.Sanitize(groupName, 50);
        if (string.IsNullOrWhiteSpace(group))
        {
            _logger.LogWarning("Попытка использовать пустое имя комнаты");
            return null;
        }

        return group;
    }
}
