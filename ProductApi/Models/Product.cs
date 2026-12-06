using System.ComponentModel.DataAnnotations;

namespace ProductApi.Models;

/// <summary>
/// Товар — модель данных для CRUD-операций REST API.
/// </summary>
public class Product
{
    /// <summary>Уникальный идентификатор товара.</summary>
    public int Id { get; set; }

    /// <summary>Наименование товара.</summary>
    [Required(ErrorMessage = "Имя товара обязательно")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Имя должно содержать от 2 до 100 символов")]
    public string Name { get; set; } = string.Empty;

    /// <summary>Цена товара (должна быть больше нуля).</summary>
    [Range(0.01, 1_000_000, ErrorMessage = "Цена должна быть в диапазоне от 0.01 до 1 000 000")]
    public decimal Price { get; set; }

    /// <summary>Категория товара.</summary>
    [Required(ErrorMessage = "Категория обязательна")]
    [StringLength(50)]
    public string Category { get; set; } = string.Empty;
}
