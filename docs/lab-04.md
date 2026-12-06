# Лабораторная работа № 4

**Тема:** Интеграция Entity Framework Core. Миграции и операции CRUD с использованием базы данных SQL Server.

**Проект:** [`CustomerOrderApi`](../CustomerOrderApi)

---

## 1. Постановка задачи

1. Подключить EF Core и провайдер SQL Server к проекту ЛР № 3.
2. Создать контекст `AppDbContext` и настроить строку подключения.
3. Выполнить миграции для создания базы.
4. Заменить хранение в памяти на работу с БД.
5. Реализовать начальное заполнение (seeding) тестовыми данными.
6. Обновить контроллеры под EF Core и проверить CRUD через Swagger/Postman.

## 2. Пакеты

`CustomerOrderApi.csproj`:

```xml
<PackageReference Include="Microsoft.EntityFrameworkCore.SqlServer" Version="8.0.8" />
<PackageReference Include="Microsoft.EntityFrameworkCore.Design" Version="8.0.8">
  <PrivateAssets>all</PrivateAssets>
</PackageReference>
```

Пояснения:

* `Microsoft.EntityFrameworkCore.SqlServer` — провайдер SQL Server;
* `Microsoft.EntityFrameworkCore.Design` — инструменты для `dotnet ef` / миграций.

## 3. Контекст данных

`Data/AppDbContext.cs`:

```csharp
public class AppDbContext : IdentityDbContext<IdentityUser>   // Identity добавлен в ЛР № 5
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();   // ЛР № 8

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Order>()
            .HasOne(o => o.Customer)
            .WithMany(c => c.Orders)
            .HasForeignKey(o => o.CustomerId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<Order>().Property(o => o.Amount).HasPrecision(18, 2);

        modelBuilder.Entity<Customer>().HasIndex(c => c.Email).IsUnique();

        SeedData(modelBuilder);
    }

    private static void SeedData(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Customer>().HasData(
            new Customer { Id = 1, Name = "Иван Иванов", Email = "ivan@example.com", Phone = "+375291111111" },
            new Customer { Id = 2, Name = "Мария Петрова", Email = "maria@example.com", Phone = "+375292222222" },
            new Customer { Id = 3, Name = "Пётр Сидоров", Email = "petr@example.com", Phone = null });

        modelBuilder.Entity<Order>().HasData(
            new Order { Id = 1, CustomerId = 1, Product = "Ноутбук",    Amount = 50000m, CreatedAt = new DateTime(2025,10,10,0,0,0,DateTimeKind.Utc) },
            new Order { Id = 2, CustomerId = 2, Product = "Смартфон",   Amount = 30000m, CreatedAt = new DateTime(2025,12,10,0,0,0,DateTimeKind.Utc) },
            new Order { Id = 3, CustomerId = 1, Product = "Монитор",    Amount = 800m,   CreatedAt = new DateTime(2025,11,1,0,0,0,DateTimeKind.Utc) },
            new Order { Id = 4, CustomerId = 3, Product = "Клавиатура", Amount = 150m,   CreatedAt = new DateTime(2025,11,20,0,0,0,DateTimeKind.Utc) });
    }
}
```

## 4. Строка подключения

`appsettings.json` (Windows + SQL Server Express):

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Server=.\\SQLEXPRESS;Database=CustomerOrderDb;Trusted_Connection=True;TrustServerCertificate=True"
  }
}
```

Для SQL Server в Linux/Docker — через переменную окружения (см. ЛР № 10):

```bash
export ConnectionStrings__DefaultConnection="Server=localhost,1433;Database=CustomerOrderDb;User Id=sa;Password=YourStrong!Passw0rd;TrustServerCertificate=True;Encrypt=False"
```

Регистрация в DI (`Program.cs`):

```csharp
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection"),
        sql => sql.EnableRetryOnFailure(5, TimeSpan.FromSeconds(5), null)));
```

## 5. Миграции

### Генерация миграции (Visual Studio → Package Manager Console)

```powershell
Add-Migration InitialCreate
Update-Database
```

### Генерация через .NET CLI (кроссплатформенно)

```bash
dotnet tool install --global dotnet-ef
dotnet ef migrations add InitialCreate --project CustomerOrderApi
dotnet ef database update --project CustomerOrderApi
```

В каталоге `Migrations/` появляются:

| Файл | Назначение |
|---|---|
| `20251201000000_InitialCreate.cs` | операции `Up`/`Down`: создание таблиц, индексов, seed-данных |
| `20251201000000_InitialCreate.Designer.cs` | метаданные миграции + снимок модели после её применения |
| `AppDbContextModelSnapshot.cs` | снимок актуальной модели для расчёта следующих миграций |

Миграция создаёт таблицы `Customers`, `Orders`, `ChatMessages`, таблицы
Identity (`AspNetUsers`, `AspNetRoles`, `AspNetUserRoles`, …) и историю миграций
`__EFMigrationsHistory`.

### Автоматическое применение при старте

`Data/DatabaseMigrationService.cs` — `BackgroundService`, который при запуске
приложения применяет миграции с 10 повторными попытками (важно для Docker,
где SQL Server может стартовать дольше API):

```csharp
await context.Database.MigrateAsync(stoppingToken);
await IdentitySeeder.SeedAsync(_services, _configuration, _logger);   // роли + администратор
```

Регистрация:

```csharp
builder.Services.AddHostedService<DatabaseMigrationService>();
```

## 6. Контроллеры на EF Core

До (ЛР № 3) — статический `List<Customer>`. После — контекст:

```csharp
private readonly AppDbContext _context;

[HttpGet]
public async Task<ActionResult<IEnumerable<Customer>>> GetAll(string sortBy = "id", bool desc = false)
{
    IQueryable<Customer> query = _context.Customers.AsNoTracking();
    ...
    return Ok(await query.ToListAsync());
}

[HttpGet("{id:int:min(1)}")]
public async Task<IActionResult> GetById(int id)
{
    var customer = await _context.Customers
        .Include(c => c.Orders)        // жадная загрузка связей
        .AsNoTracking()
        .FirstOrDefaultAsync(c => c.Id == id);

    return customer is null ? NotFound(new { message = $"Клиент с Id={id} не найден" }) : Ok(customer);
}

[HttpPost]
public async Task<IActionResult> Create([FromBody] Customer customer)
{
    if (await _context.Customers.AnyAsync(c => c.Email == customer.Email))
        return Conflict(new { message = $"Клиент с email {customer.Email} уже существует" });

    _context.Customers.Add(customer);
    await _context.SaveChangesAsync();
    return CreatedAtAction(nameof(GetById), new { id = customer.Id }, customer);
}
```

`OrdersController` дополнительно поддерживает фильтрацию по клиенту,
диапазону сумм и дат, а также пагинацию:

```csharp
var total = await query.CountAsync();
var items = await query.OrderByDescending(o => o.CreatedAt)
                       .Skip((page - 1) * pageSize).Take(pageSize)
                       .ToListAsync();
```

Дату создания заказа клиент не задаёт — сервер сам проставляет `DateTime.UtcNow`:

```csharp
order.Id = 0;
order.CreatedAt = DateTime.UtcNow;
order.Customer = null;
_context.Orders.Add(order);
await _context.SaveChangesAsync();
```

## 7. Проверка

```bash
dotnet run --project CustomerOrderApi     # http://localhost:5020/swagger
```

```bash
# Список клиентов (из БД, включая seed-данные)
curl http://localhost:5020/api/customers

# Клиент с заказами
curl http://localhost:5020/api/customers/1

# Заказы клиента
curl http://localhost:5020/api/orders/customer/1

# Фильтр по сумме и пагинация
curl "http://localhost:5020/api/orders?minAmount=1000&page=1&pageSize=5"

# Создание клиента и заказа
curl -X POST http://localhost:5020/api/customers \
     -H "Content-Type: application/json" \
     -d '{"name":"Сергей Новиков","email":"sergey@example.com"}'

curl -X POST http://localhost:5020/api/orders \
     -H "Content-Type: application/json" \
     -d '{"customerId":1,"product":"Принтер","amount":250.75}'
```

Проверка в SQL Server Management Studio:

```sql
SELECT * FROM dbo.Customers;
SELECT * FROM dbo.Orders;
SELECT * FROM dbo.__EFMigrationsHistory;
```

## 8. Выводы

EF Core позволяет работать с реляционной БД через объектную модель: LINQ
транслируется в параметризованный SQL, миграции синхронизируют схему, а
`HasData` обеспечивает начальное наполнение. Замена хранилища «в памяти» на
`DbContext` потребовала лишь изменения контроллеров — интерфейс API остался
прежним.
