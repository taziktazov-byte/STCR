# Лабораторная работа № 8

**Тема:** Реализация чата с использованием SignalR и WebSocket.

**Проект:** [`CustomerOrderApi`](../CustomerOrderApi)

---

## 1. Постановка задачи

Реализовать модуль чата на SignalR, поддерживающий:

* общий канал (все пользователи);
* личные сообщения с администратором (one-to-one);
* приватные сообщения конкретному пользователю;
* комнаты (группы) — вход, отправка, выход;
* интеграцию с JWT-авторизацией (доступ только авторизованным);
* сохранение истории сообщений в БД и загрузку последних сообщений;
* клиентскую HTML-страницу с переключением режимов.

## 2. Архитектура

```
Браузер (chat.html) ──HTTP──▶ /api/auth/login ──▶ JWT
        │
        ├── SignalR (WebSocket, fallback SSE/Long Polling) ──▶ /chatHub ──▶ ChatHub
        │                                                        │
        │                                                        ├── ChatConnectionRegistry (ConnectionId ↔ User)
        │                                                        ├── AppDbContext (ChatMessages)
        │                                                        └── MessageSanitizer (ЛР № 9)
        └── REST ──▶ /api/chat/history, /api/chat/group/{g}, /api/chat/private/{u}
```

## 3. Модель и таблица истории

`Models/ChatMessage.cs`:

```csharp
public class ChatMessage
{
    public long Id { get; set; }
    public Guid ClientMessageId { get; set; }
    public string FromUserId { get; set; } = "anonymous";
    public string FromUsername { get; set; } = string.Empty;
    public string? ToUserId { get; set; }
    public string? ToUsername { get; set; }
    public string? GroupName { get; set; }
    public string Text { get; set; } = string.Empty;
    public DateTime SentAt { get; set; }
    public bool IsRead { get; set; }
}
```

В `AppDbContext` — `DbSet<ChatMessage>` и индексы по `(GroupName, SentAt)`,
`(ToUserId, SentAt)`, `(FromUserId, SentAt)`. Таблица создаётся миграцией
`InitialCreate` (ЛР № 4).

## 4. Регистрация SignalR (`Program.cs`)

```csharp
builder.Services.AddSignalR(options =>
{
    options.MaximumReceiveMessageSize = 32 * 1024;
    options.EnableDetailedErrors = builder.Environment.IsDevelopment();
});

builder.Services.AddSingleton<ChatConnectionRegistry>();

// ...

app.MapHub<ChatHub>("/chatHub");
```

Также в `AddJwtBearer` добавлен приём токена из query-строки — WebSocket
не поддерживает заголовок `Authorization` при подключении из браузера:

```csharp
OnMessageReceived = context =>
{
    var accessToken = context.Request.Query["access_token"];
    if (!string.IsNullOrEmpty(accessToken) &&
        context.HttpContext.Request.Path.StartsWithSegments("/chatHub"))
    {
        context.Token = accessToken;
    }
    return Task.CompletedTask;
}
```

## 5. Реестр подключений

`Services/ChatConnectionRegistry.cs` — потокобезопасное хранилище
`ConnectionId → ChatUser` и `Username → набор ConnectionId` (поддержка
нескольких устройств одного пользователя):

```csharp
public void Register(string connectionId, string username, string userId, IReadOnlyCollection<string>? roles = null)
{
    _byConnection[connectionId] = new ChatUser(username, userId, roles ?? Array.Empty<string>());
    _byUser.GetOrAdd(username, _ => new ConcurrentDictionary<string, byte>())[connectionId] = 0;
}
```

## 6. Хаб чата

`Hubs/ChatHub.cs`:

```csharp
[Authorize]
public class ChatHub : Hub
{
    public const string AdminUserName = "admin@example.com";

    // Методы, вызываемые клиентом:
    public async Task Register(string? username);                 // регистрация имени
    public async Task SendMessageToAll(string message);           // общий чат
    public async Task SendMessageToAdmin(string message);         // приват с админом
    public async Task SendPrivateMessage(string toUsername, string message);
    public async Task JoinGroup(string groupName);                // + история комнаты
    public async Task LeaveGroup(string groupName);
    public async Task SendMessageToGroup(string groupName, string message);
    public Task<Dictionary<string, int>> GetOnlineUsers();

    // События, которые сервер вызывает у клиента:
    //  Registered, ReceiveMessage, ReceivePrivateMessage, PrivateMessageSent,
    //  ReceiveSystemMessage, LoadHistory
}
```

Фрагмент общего чата (с сохранением в БД и санитизацией):

```csharp
public async Task SendMessageToAll(string message)
{
    var user = RequireRegistered();
    var text = _sanitizer.Sanitize(message);
    if (string.IsNullOrWhiteSpace(text)) return;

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
```

Приватное сообщение доставляется на все подключения получателя, а
отправителю приходит подтверждение:

```csharp
foreach (var connectionId in _registry.GetConnections(toUsername))
    await Clients.Client(connectionId)
        .SendAsync("ReceivePrivateMessage", from.Username, entity.Text, entity.SentAt);

await Clients.Caller.SendAsync("PrivateMessageSent", toUsername, entity.Text, entity.SentAt);
```

При `Register` клиенту отправляются последние 20 сообщений общего чата
(`LoadHistory`), при `JoinGroup` — последние 20 сообщений комнаты.

## 7. Клиентская страница

`wwwroot/chat.html` + локальная копия клиента
`wwwroot/lib/signalr.min.js` (пакет `@microsoft/signalr` 8.0.7), поэтому
страница работает без доступа к CDN.

Основные элементы интерфейса:

* экран входа: email/пароль, кнопка входа и кнопка регистрации;
* выбор режима: общий чат / чат с администратором / комната / приватный пользователь;
* выбор комнаты (`General`, `Support`, `Sales`) и кнопки «Присоединиться»/«Покинуть»;
* список пользователей онлайн;
* лента сообщений с разными стилями для системных, приватных и исторических сообщений.

Подключение:

```javascript
const connection = new signalR.HubConnectionBuilder()
    .withUrl("/chatHub", { accessTokenFactory: () => localStorage.getItem("customerOrderApi.jwt") ?? "" })
    .withAutomaticReconnect([0, 2000, 5000, 10000, 20000])
    .build();

connection.on("ReceiveMessage", (user, message, time) => addMessage("", `${user}: ${message}`, time));
connection.on("ReceivePrivateMessage", (user, message, time) => addMessage("private", `[Приват] ${user}: ${message}`, time));
connection.on("ReceiveSystemMessage", (message) => addMessage("system", `[Система] ${message}`));
connection.on("LoadHistory", (messages) => messages.forEach(m => addMessage("history", `${m.fromUsername}: ${m.text}`, m.sentAt)));

await connection.start();
await connection.invoke("Register", currentUser);
```

Вход получает JWT через `/api/auth/login`, сохраняет его в `localStorage` и
передаёт в SignalR через `accessTokenFactory`. При обрыве связи
`withAutomaticReconnect()` переподключается и повторно вызывает `Register`.

## 8. REST-доступ к истории

`Controllers/ChatController.cs` (доступ только авторизованным):

| Метод | Маршрут | Назначение |
|---|---|---|
| GET | `/api/chat/history?take=50` | последние сообщения общего чата |
| GET | `/api/chat/group/Support` | история комнаты |
| GET | `/api/chat/private/user@example.com` | личная переписка |

## 9. Тестирование

1. Запустите приложение: `dotnet run --project CustomerOrderApi`.
2. Откройте <http://localhost:5020/chat.html> в двух разных браузерах (или в
   обычном и приватном окне).
3. В первом окне войдите как `admin@example.com / Admin123!`, во втором —
   зарегистрируйте `user@example.com / User123!`.
4. **Общий чат:** отправьте сообщение из окна пользователя — оно появится в
   обоих окнах и сохранится в БД.
5. **Приват с админом:** режим «Чат с администратором» — сообщение видит только
   администратор, у отправителя остаётся копия.
6. **Комнаты:** администратор входит в `Support`, пользователь — в `General`.
   Сообщения в комнату видны только её участникам.
7. **Приват по имени:** пользователь → `admin@example.com` и наоборот.
8. Закройте вкладку — остальные получат системное сообщение
   «... отключился» (`OnDisconnectedAsync`).
9. Проверьте историю:

```bash
curl http://localhost:5020/api/chat/history -H "Authorization: Bearer $TOKEN"
```

## 10. Масштабирование

Один экземпляр приложения хранит подключения в памяти, поэтому при нескольких
инстансах за балансировщиком сообщения не будут доставляться пользователям на
других серверах. Решения:

* **Redis backplane** — `Microsoft.AspNetCore.SignalR.StackExchangeRedis`,
  `services.AddSignalR().AddStackExchangeRedis("<connection>")`;
* **Azure SignalR Service** — полностью управляемый сервис, снимающий нагрузку
  с приложения;
* **sticky sessions** — обязательны, если используется Long Polling;
* реестр подключений и историю сообщений в таком случае лучше вынести в общее
  хранилище (Redis, SQL), как это уже сделано для `ChatMessages`.

## 11. Выводы

SignalR скрывает низкоуровневую работу с WebSocket: достаточно объявить хаб и
вызывать методы клиента. Группы позволяют реализовать комнаты без ручного
учёта подписок, а сохранение сообщений в БД даёт историю при переподключении.
Атрибут `[Authorize]` и передача JWT через `accessTokenFactory` ограничивают
доступ к чату авторизованными пользователями.
