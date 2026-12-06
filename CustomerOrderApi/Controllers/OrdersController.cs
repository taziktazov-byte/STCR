using CustomerOrderApi.Data;
using CustomerOrderApi.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CustomerOrderApi.Controllers;

/// <summary>
/// CRUD-операции над заказами (ЛР № 3–4).
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Produces("application/json")]
public class OrdersController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly ILogger<OrdersController> _logger;

    /// <summary>Создаёт контроллер с контекстом БД.</summary>
    public OrdersController(AppDbContext context, ILogger<OrdersController> logger)
    {
        _context = context;
        _logger = logger;
    }

    /// <summary>
    /// Получить заказы с фильтрацией по клиенту, диапазону сумм, дат и пагинацией.
    /// </summary>
    /// <param name="customerId">Фильтр по клиенту.</param>
    /// <param name="minAmount">Минимальная сумма.</param>
    /// <param name="maxAmount">Максимальная сумма.</param>
    /// <param name="from">Начало периода (UTC).</param>
    /// <param name="to">Конец периода (UTC).</param>
    /// <param name="page">Номер страницы.</param>
    /// <param name="pageSize">Размер страницы (1–100).</param>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetAll(
        int? customerId = null,
        decimal? minAmount = null,
        decimal? maxAmount = null,
        DateTime? from = null,
        DateTime? to = null,
        int page = 1,
        int pageSize = 10)
    {
        if (page < 1 || pageSize is < 1 or > 100)
        {
            return BadRequest("Параметры пагинации некорректны: page ≥ 1, 1 ≤ pageSize ≤ 100.");
        }

        IQueryable<Order> query = _context.Orders
            .Include(o => o.Customer)
            .AsNoTracking();

        if (customerId.HasValue)
        {
            query = query.Where(o => o.CustomerId == customerId.Value);
        }

        if (minAmount.HasValue)
        {
            query = query.Where(o => o.Amount >= minAmount.Value);
        }

        if (maxAmount.HasValue)
        {
            query = query.Where(o => o.Amount <= maxAmount.Value);
        }

        if (from.HasValue)
        {
            query = query.Where(o => o.CreatedAt >= from.Value);
        }

        if (to.HasValue)
        {
            query = query.Where(o => o.CreatedAt <= to.Value);
        }

        var total = await query.CountAsync();
        var items = await query
            .OrderByDescending(o => o.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return Ok(new
        {
            items,
            page,
            pageSize,
            totalCount = total,
            totalPages = (int)Math.Ceiling(total / (double)pageSize)
        });
    }

    /// <summary>Получить заказ по идентификатору.</summary>
    /// <param name="id">Идентификатор заказа.</param>
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(Order), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(int id)
    {
        var order = await _context.Orders
            .Include(o => o.Customer)
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == id);

        return order is null
            ? NotFound(new { message = $"Заказ с Id={id} не найден" })
            : Ok(order);
    }

    /// <summary>Получить заказы конкретного клиента (вложенный маршрут из ЛР № 3).</summary>
    /// <param name="customerId">Идентификатор клиента.</param>
    [HttpGet("customer/{customerId:int:min(1)}")]
    [ProducesResponseType(typeof(IEnumerable<Order>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetByCustomer(int customerId)
    {
        var orders = await _context.Orders
            .AsNoTracking()
            .Where(o => o.CustomerId == customerId)
            .OrderByDescending(o => o.CreatedAt)
            .ToListAsync();

        return Ok(orders);
    }

    /// <summary>Создать заказ. Дата создания проставляется сервером (UTC).</summary>
    /// <param name="order">Данные заказа.</param>
    /// <response code="201">Заказ создан.</response>
    /// <response code="400">Клиент не существует или данные некорректны.</response>
    [HttpPost]
    [ProducesResponseType(typeof(Order), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create([FromBody] Order order)
    {
        if (!await _context.Customers.AnyAsync(c => c.Id == order.CustomerId))
        {
            return BadRequest(new { message = $"Клиент с Id={order.CustomerId} не существует" });
        }

        order.Id = 0;                      // Id назначает база данных
        order.CreatedAt = DateTime.UtcNow; // клиент не может подменить дату
        order.Customer = null;             // навигационное свойство не сохраняем из тела запроса

        _context.Orders.Add(order);
        await _context.SaveChangesAsync();

        _logger.LogInformation("Создан заказ Id={Id} для клиента {CustomerId}", order.Id, order.CustomerId);
        return CreatedAtAction(nameof(GetById), new { id = order.Id }, order);
    }

    /// <summary>Обновить заказ.</summary>
    /// <param name="id">Идентификатор заказа.</param>
    /// <param name="updated">Новые данные.</param>
    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(Order), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(int id, [FromBody] Order updated)
    {
        var order = await _context.Orders.FindAsync(id);
        if (order is null)
        {
            return NotFound(new { message = $"Заказ с Id={id} не найден" });
        }

        if (!await _context.Customers.AnyAsync(c => c.Id == updated.CustomerId))
        {
            return BadRequest(new { message = $"Клиент с Id={updated.CustomerId} не существует" });
        }

        order.CustomerId = updated.CustomerId;
        order.Product = updated.Product;
        order.Amount = updated.Amount;

        await _context.SaveChangesAsync();
        return Ok(order);
    }

    /// <summary>Удалить заказ.</summary>
    /// <param name="id">Идентификатор заказа.</param>
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(int id)
    {
        var order = await _context.Orders.FindAsync(id);
        if (order is null)
        {
            return NotFound(new { message = $"Заказ с Id={id} не найден" });
        }

        _context.Orders.Remove(order);
        await _context.SaveChangesAsync();
        return NoContent();
    }
}
