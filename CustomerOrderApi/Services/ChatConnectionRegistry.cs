using System.Collections.Concurrent;

namespace CustomerOrderApi.Services;

/// <summary>
/// Потокобезопасный реестр подключений SignalR (ЛР № 8):
/// ConnectionId → пользователь и пользователь → набор ConnectionId.
/// Регистрируется как singleton.
/// </summary>
public class ChatConnectionRegistry
{
    private readonly ConcurrentDictionary<string, ChatUser> _byConnection = new();
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, byte>> _byUser = new();

    /// <summary>Регистрирует подключение под указанным отображаемым именем.</summary>
    public void Register(string connectionId, string username, string userId, IReadOnlyCollection<string>? roles = null)
    {
        var user = new ChatUser(username, userId, roles ?? Array.Empty<string>());
        _byConnection[connectionId] = user;

        var connections = _byUser.GetOrAdd(username, _ => new ConcurrentDictionary<string, byte>());
        connections[connectionId] = 0;
    }

    /// <summary>Возвращает информацию о пользователе по подключению.</summary>
    public ChatUser? FindByConnection(string connectionId)
        => _byConnection.TryGetValue(connectionId, out var user) ? user : null;

    /// <summary>Возвращает все подключения указанного имени пользователя.</summary>
    public IReadOnlyCollection<string> GetConnections(string username)
        => _byUser.TryGetValue(username, out var connections)
            ? connections.Keys.ToArray()
            : Array.Empty<string>();

    /// <summary>Удаляет подключение и возвращает ранее привязанного пользователя.</summary>
    public ChatUser? Remove(string connectionId)
    {
        if (!_byConnection.TryRemove(connectionId, out var user))
        {
            return null;
        }

        if (_byUser.TryGetValue(user.Username, out var connections))
        {
            connections.TryRemove(connectionId, out _);
            if (connections.IsEmpty)
            {
                _byUser.TryRemove(user.Username, out _);
            }
        }

        return user;
    }

    /// <summary>Снимок всех онлайн-пользователей (имя → количество подключений).</summary>
    public Dictionary<string, int> GetOnlineUsers()
        => _byUser.ToDictionary(pair => pair.Key, pair => pair.Value.Count);
}

/// <summary>Сведения о пользователе SignalR-подключения.</summary>
/// <param name="Username">Отображаемое имя.</param>
/// <param name="UserId">Идентификатор Identity (или "anonymous").</param>
/// <param name="Roles">Роли пользователя.</param>
public record ChatUser(string Username, string UserId, IReadOnlyCollection<string> Roles)
{
    /// <summary>Признак администратора.</summary>
    public bool IsAdmin => Roles.Contains("Admin", StringComparer.OrdinalIgnoreCase)
                          || Username.Equals("Admin", StringComparison.OrdinalIgnoreCase)
                          || Username.Equals("admin@example.com", StringComparison.OrdinalIgnoreCase);
}
