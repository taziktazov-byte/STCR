using Microsoft.AspNetCore.Mvc;
using ProductApi.Models;

namespace ProductApi.Controllers;

/// <summary>
/// CRUD-контроллер товаров (лабораторная работа № 2).
/// Реализует пагинацию, фильтрацию, сортировку, валидацию и корректные HTTP-статусы.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Produces("application/json")]
public class ProductsController : ControllerBase
{
    // В ЛР № 2 данные хранятся в памяти. С ЛР № 4 хранилище реализовано
    // средствами Entity Framework Core в проекте CustomerOrderApi.
    private static readonly List<Product> Products = new()
    {
        new Product { Id = 1, Name = "Laptop", Price = 1500, Category = "Electronics" },
        new Product { Id = 2, Name = "Mouse", Price = 25, Category = "Accessories" },
        new Product { Id = 3, Name = "Keyboard", Price = 45, Category = "Accessories" },
        new Product { Id = 4, Name = "Monitor", Price = 300, Category = "Electronics" },
        new Product { Id = 5, Name = "Headphones", Price = 120, Category = "Audio" },
        new Product { Id = 6, Name = "Webcam", Price = 80, Category = "Accessories" }
    };

    private static readonly object SyncRoot = new();
    private readonly ILogger<ProductsController> _logger;

    /// <summary>Создаёт контроллер.</summary>
    public ProductsController(ILogger<ProductsController> logger) => _logger = logger;

    /// <summary>
    /// Получить товары: фильтрация по категории и подстроке имени, сортировка и пагинация.
    /// </summary>
    /// <param name="page">Номер страницы (с 1).</param>
    /// <param name="pageSize">Размер страницы (1–50).</param>
    /// <param name="category">Фильтр по категории.</param>
    /// <param name="search">Поиск по названию.</param>
    /// <param name="sortBy">Сортировка: name | price.</param>
    /// <param name="desc">По убыванию.</param>
    /// <response code="200">Страница товаров.</response>
    /// <response code="400">Неверные параметры пагинации.</response>
    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<Product>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public ActionResult<PagedResult<Product>> GetAll(
        int page = 1,
        int pageSize = 2,
        string? category = null,
        string? search = null,
        string sortBy = "name",
        bool desc = false)
    {
        if (page < 1 || pageSize < 1 || pageSize > 50)
        {
            return BadRequest("Параметры пагинации некорректны: page >= 1, 1 <= pageSize <= 50.");
        }

        var query = Products.AsEnumerable();

        if (!string.IsNullOrWhiteSpace(category))
        {
            query = query.Where(p => p.Category.Equals(category, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            query = query.Where(p => p.Name.Contains(search, StringComparison.OrdinalIgnoreCase));
        }

        query = sortBy.ToLowerInvariant() switch
        {
            "price" => desc ? query.OrderByDescending(p => p.Price) : query.OrderBy(p => p.Price),
            _ => desc ? query.OrderByDescending(p => p.Name) : query.OrderBy(p => p.Name)
        };

        var filtered = query.ToList();
        var items = filtered.Skip((page - 1) * pageSize).Take(pageSize).ToList();

        return Ok(new PagedResult<Product>(items, page, pageSize, filtered.Count));
    }

    /// <summary>Получить товар по идентификатору.</summary>
    /// <param name="id">Идентификатор товара.</param>
    /// <response code="200">Товар найден.</response>
    /// <response code="404">Товар не найден.</response>
    [HttpGet("{id:int:min(1)}")]
    [ProducesResponseType(typeof(Product), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<Product> GetById([FromRoute] int id)
    {
        var product = Products.FirstOrDefault(p => p.Id == id);
        if (product is null)
        {
            _logger.LogWarning("Товар с Id={Id} не найден", id);
            return NotFound(new { message = $"Товар с Id={id} не найден" });
        }

        return Ok(product);
    }

    /// <summary>Получить товары категории.</summary>
    /// <param name="name">Название категории (без учёта регистра).</param>
    /// <response code="200">Список товаров.</response>
    /// <response code="404">Категория пуста.</response>
    [HttpGet("category/{name}")]
    [ProducesResponseType(typeof(IEnumerable<Product>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<IEnumerable<Product>> GetByCategory([FromRoute] string name)
    {
        var items = Products
            .Where(p => p.Category.Equals(name, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (items.Count == 0)
        {
            return NotFound(new { message = $"В категории «{name}» нет товаров" });
        }

        return Ok(items);
    }

    /// <summary>Создать товар.</summary>
    /// <param name="product">Данные товара.</param>
    /// <response code="201">Товар создан.</response>
    /// <response code="400">Неверные данные.</response>
    [HttpPost]
    [ProducesResponseType(typeof(Product), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public ActionResult<Product> Create([FromBody] Product product)
    {
        if (string.IsNullOrWhiteSpace(product.Name)
            || product.Price <= 0
            || string.IsNullOrWhiteSpace(product.Category))
        {
            _logger.LogWarning("Попытка создать товар с неверными данными: {@Product}", product);
            return BadRequest("Неверные данные для создания товара.");
        }

        lock (SyncRoot)
        {
            product.Id = Products.Count == 0 ? 1 : Products.Max(p => p.Id) + 1;
            Products.Add(product);
        }

        _logger.LogInformation("Создан товар Id={Id}", product.Id);
        return CreatedAtAction(nameof(GetById), new { id = product.Id }, product);
    }

    /// <summary>Обновить товар.</summary>
    /// <param name="id">Идентификатор товара.</param>
    /// <param name="updatedProduct">Новые данные.</param>
    [HttpPut("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult Update([FromRoute] int id, [FromBody] Product updatedProduct)
    {
        var product = Products.FirstOrDefault(p => p.Id == id);
        if (product is null)
        {
            return NotFound(new { message = $"Товар с Id={id} не найден" });
        }

        if (string.IsNullOrWhiteSpace(updatedProduct.Name)
            || updatedProduct.Price <= 0
            || string.IsNullOrWhiteSpace(updatedProduct.Category))
        {
            return BadRequest("Неверные данные для обновления товара.");
        }

        product.Name = updatedProduct.Name;
        product.Price = updatedProduct.Price;
        product.Category = updatedProduct.Category;

        _logger.LogInformation("Обновлён товар Id={Id}", id);
        return NoContent();
    }

    /// <summary>Удалить товар.</summary>
    /// <param name="id">Идентификатор товара.</param>
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult Delete([FromRoute] int id)
    {
        var product = Products.FirstOrDefault(p => p.Id == id);
        if (product is null)
        {
            return NotFound(new { message = $"Товар с Id={id} не найден" });
        }

        Products.Remove(product);
        _logger.LogInformation("Удалён товар Id={Id}", id);
        return NoContent();
    }
}
