using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CustomerOrderApi.Models;

/// <summary>
/// Заказ клиента.
/// </summary>
public class Order
{
    /// <summary>Уникальный идентификатор заказа.</summary>
    public int Id { get; set; }

    /// <summary>Идентификатор клиента-владельца заказа (внешний ключ).</summary>
    [Range(1, int.MaxValue, ErrorMessage = "Идентификатор клиента должен быть положительным")]
    public int CustomerId { get; set; }

    /// <summary>Навигационное свойство на клиента.</summary>
    [ForeignKey(nameof(CustomerId))]
    public Customer? Customer { get; set; }

    /// <summary>Название товара.</summary>
    [Required(ErrorMessage = "Название товара обязательно")]
    [StringLength(150)]
    public string Product { get; set; } = string.Empty;

    /// <summary>Сумма заказа.</summary>
    [Range(0.01, 100_000_000, ErrorMessage = "Сумма заказа должна быть положительной")]
    public decimal Amount { get; set; }

    /// <summary>Дата создания заказа (UTC).</summary>
    public DateTime CreatedAt { get; set; }
}
