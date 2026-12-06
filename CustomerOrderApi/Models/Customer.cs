using System.ComponentModel.DataAnnotations;

namespace CustomerOrderApi.Models;

/// <summary>
/// Клиент (заказчик). Используется в ЛР № 3–10.
/// </summary>
public class Customer
{
    /// <summary>Уникальный идентификатор клиента.</summary>
    public int Id { get; set; }

    /// <summary>ФИО клиента.</summary>
    [Required(ErrorMessage = "Имя обязательно")]
    [StringLength(100, ErrorMessage = "Имя не должно превышать 100 символов")]
    public string Name { get; set; } = string.Empty;

    /// <summary>Адрес электронной почты.</summary>
    [Required(ErrorMessage = "Email обязателен")]
    [EmailAddress(ErrorMessage = "Некорректный email")]
    [StringLength(150)]
    public string Email { get; set; } = string.Empty;

    /// <summary>Телефон клиента (необязательное поле).</summary>
    [Phone(ErrorMessage = "Некорректный номер телефона")]
    [StringLength(30)]
    public string? Phone { get; set; }

    /// <summary>Заказы клиента.</summary>
    public ICollection<Order> Orders { get; set; } = new List<Order>();
}
