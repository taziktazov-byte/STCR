using CustomerOrderApi.Data;
using CustomerOrderApi.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CustomerOrderApi.Controllers;

/// <summary>
/// CRUD-операции над клиентами (ЛР № 3–4, поиск — ЛР № 9).
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Produces("application/json")]
public class CustomersController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly ILogger<CustomersController> _logger;

    /// <summary>Создаёт контроллер с контекстом БД.</summary>
    public CustomersController(AppDbContext context, ILogger<CustomersController> logger)
    {
        _context = context;
        _logger = logger;
    }

    /// <summary>Получить список всех клиентов.</summary>
    /// <param name="sortBy">Сортировка: name | email | id.</param>
    /// <param name="desc">По убыванию.</param>
    /// <response code="200">Список клиентов.</response>
    [HttpGet]
    [ProducesResponseType(typeof(IEnumerable<Customer>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IEnumerable<Customer>>> GetAll(string sortBy = "id", bool desc = false)
    {
        IQueryable<Customer> query = _context.Customers.AsNoTracking();

        query = (sortBy.ToLowerInvariant(), desc) switch
        {
            ("name", true) => query.OrderByDescending(c => c.Name),
            ("name", false) => query.OrderBy(c => c.Name),
            ("email", true) => query.OrderByDescending(c => c.Email),
            ("email", false) => query.OrderBy(c => c.Email),
            (_, true) => query.OrderByDescending(c => c.Id),
            _ => query.OrderBy(c => c.Id)
        };

        return Ok(await query.ToListAsync());
    }

    /// <summary>Получить клиента по идентификатору.</summary>
    /// <param name="id">Идентификатор клиента (целое число, не меньше 1).</param>
    /// <response code="200">Клиент найден.</response>
    /// <response code="404">Клиент не найден.</response>
    [HttpGet("{id:int:min(1)}")]
    [ProducesResponseType(typeof(Customer), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(int id)
    {
        var customer = await _context.Customers
            .Include(c => c.Orders)
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id);

        return customer is null
            ? NotFound(new { message = $"Клиент с Id={id} не найден" })
            : Ok(customer);
    }

    /// <summary>
    /// Безопасный поиск клиентов по имени (ЛР № 9).
    /// Используется LINQ/параметризация EF Core: пользовательский ввод не попадает в SQL как код.
    /// </summary>
    /// <param name="name">Подстрока для поиска по имени.</param>
    /// <response code="200">Найденные клиенты (возможно, пустой список).</response>
    [HttpGet("search")]
    [ProducesResponseType(typeof(IEnumerable<Customer>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Search(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return Ok(Array.Empty<Customer>());
        }

        // EF Core транслирует Contains в параметризованный LIKE — инъекция невозможна.
        var customers = await _context.Customers
            .AsNoTracking()
            .Where(c => c.Name.Contains(name))
            .OrderBy(c => c.Name)
            .ToListAsync();

        return Ok(customers);
    }

    /// <summary>Создать нового клиента.</summary>
    /// <param name="customer">Данные клиента.</param>
    /// <response code="201">Клиент создан.</response>
    /// <response code="400">Некорректные данные.</response>
    /// <response code="409">Клиент с таким email уже существует.</response>
    [HttpPost]
    [ProducesResponseType(typeof(Customer), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create([FromBody] Customer customer)
    {
        if (await _context.Customers.AnyAsync(c => c.Email == customer.Email))
        {
            return Conflict(new { message = $"Клиент с email {customer.Email} уже существует" });
        }

        _context.Customers.Add(customer);
        await _context.SaveChangesAsync();

        return CreatedAtAction(nameof(GetById), new { id = customer.Id }, customer);
    }

    /// <summary>Обновить данные клиента.</summary>
    /// <param name="id">Идентификатор клиента.</param>
    /// <param name="updated">Новые данные.</param>
    /// <response code="200">Клиент обновлён.</response>
    /// <response code="404">Клиент не найден.</response>
    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(Customer), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(int id, [FromBody] Customer updated)
    {
        var customer = await _context.Customers.FindAsync(id);
        if (customer is null)
        {
            return NotFound(new { message = $"Клиент с Id={id} не найден" });
        }

        customer.Name = updated.Name;
        customer.Email = updated.Email;
        customer.Phone = updated.Phone;

        await _context.SaveChangesAsync();
        return Ok(customer);
    }

    /// <summary>Удалить клиента вместе с его заказами (каскадное удаление).</summary>
    /// <param name="id">Идентификатор клиента.</param>
    /// <response code="204">Клиент удалён.</response>
    /// <response code="404">Клиент не найден.</response>
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(int id)
    {
        var customer = await _context.Customers.FindAsync(id);
        if (customer is null)
        {
            return NotFound(new { message = $"Клиент с Id={id} не найден" });
        }

        _context.Customers.Remove(customer);
        await _context.SaveChangesAsync();

        _logger.LogInformation("Удалён клиент Id={Id}", id);
        return NoContent();
    }
}
