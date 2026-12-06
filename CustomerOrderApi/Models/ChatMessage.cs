using System.ComponentModel.DataAnnotations;

namespace CustomerOrderApi.Models;

/// <summary>
/// Сообщение чата (ЛР № 8). Хранится в БД, чтобы загружать историю при подключении.
/// </summary>
public class ChatMessage
{
    /// <summary>Первичный ключ (Identity-столбец).</summary>
    public long Id { get; set; }

    /// <summary>Уникальный идентификатор сообщения, сгенерированный клиентом.</summary>
    public Guid ClientMessageId { get; set; }

    /// <summary>Идентификатор отправителя (AspNetUsers.Id) либо "anonymous".</summary>
    [MaxLength(450)]
    public string FromUserId { get; set; } = "anonymous";

    /// <summary>Отображаемое имя отправителя.</summary>
    [MaxLength(100)]
    public string FromUsername { get; set; } = string.Empty;

    /// <summary>Идентификатор получателя для приватных сообщений.</summary>
    [MaxLength(450)]
    public string? ToUserId { get; set; }

    /// <summary>Имя получателя для приватных сообщений.</summary>
    [MaxLength(100)]
    public string? ToUsername { get; set; }

    /// <summary>Имя комнаты (группы) для групповых сообщений.</summary>
    [MaxLength(100)]
    public string? GroupName { get; set; }

    /// <summary>Текст сообщения (всегда HTML-экранируется при выводе на клиенте — ЛР № 9).</summary>
    [Required]
    [MaxLength(4000)]
    public string Text { get; set; } = string.Empty;

    /// <summary>Момент отправки (UTC).</summary>
    public DateTime SentAt { get; set; }

    /// <summary>Признак прочтения (для приватных сообщений).</summary>
    public bool IsRead { get; set; }
}
