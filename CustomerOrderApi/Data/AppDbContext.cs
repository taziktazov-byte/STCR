using CustomerOrderApi.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace CustomerOrderApi.Data;

/// <summary>
/// Контекст базы данных приложения.
/// Наследуется от <see cref="IdentityDbContext{TUser}"/>, поэтому содержит таблицы
/// пользователей, ролей и claims ASP.NET Identity (ЛР № 5), а также таблицы
/// Customers/Orders (ЛР № 4) и ChatMessages (ЛР № 8).
/// </summary>
public class AppDbContext : IdentityDbContext<IdentityUser>
{
    /// <summary>Создаёт контекст с указанными параметрами подключения.</summary>
    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }

    /// <summary>Таблица клиентов.</summary>
    public DbSet<Customer> Customers => Set<Customer>();

    /// <summary>Таблица заказов.</summary>
    public DbSet<Order> Orders => Set<Order>();

    /// <summary>Таблица сообщений чата.</summary>
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Связь «один клиент — много заказов».
        modelBuilder.Entity<Order>()
            .HasOne(o => o.Customer)
            .WithMany(c => c.Orders)
            .HasForeignKey(o => o.CustomerId)
            .OnDelete(DeleteBehavior.Cascade);

        // Денежные поля: точность decimal(18,2).
        modelBuilder.Entity<Order>()
            .Property(o => o.Amount)
            .HasPrecision(18, 2);

        // Индексы для быстрого поиска клиентов по email.
        modelBuilder.Entity<Customer>()
            .HasIndex(c => c.Email)
            .IsUnique();

        // Индексы для выборки истории чата.
        modelBuilder.Entity<ChatMessage>(builder =>
        {
            builder.HasKey(m => m.Id);
            builder.Property(m => m.Text).HasMaxLength(4000);
            builder.HasIndex(m => new { m.GroupName, m.SentAt });
            builder.HasIndex(m => new { m.ToUserId, m.SentAt });
            builder.HasIndex(m => new { m.FromUserId, m.SentAt });
        });

        SeedData(modelBuilder);
    }

    /// <summary>
    /// Начальное заполнение БД (seeding) — данные попадают в таблицы при первой миграции.
    /// </summary>
    private static void SeedData(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Customer>().HasData(
            new Customer { Id = 1, Name = "Иван Иванов", Email = "ivan@example.com", Phone = "+375291111111" },
            new Customer { Id = 2, Name = "Мария Петрова", Email = "maria@example.com", Phone = "+375292222222" },
            new Customer { Id = 3, Name = "Пётр Сидоров", Email = "petr@example.com", Phone = null });

        modelBuilder.Entity<Order>().HasData(
            new Order { Id = 1, CustomerId = 1, Product = "Ноутбук", Amount = 50000m, CreatedAt = new DateTime(2025, 10, 10, 0, 0, 0, DateTimeKind.Utc) },
            new Order { Id = 2, CustomerId = 2, Product = "Смартфон", Amount = 30000m, CreatedAt = new DateTime(2025, 12, 10, 0, 0, 0, DateTimeKind.Utc) },
            new Order { Id = 3, CustomerId = 1, Product = "Монитор", Amount = 800m, CreatedAt = new DateTime(2025, 11, 1, 0, 0, 0, DateTimeKind.Utc) },
            new Order { Id = 4, CustomerId = 3, Product = "Клавиатура", Amount = 150m, CreatedAt = new DateTime(2025, 11, 20, 0, 0, 0, DateTimeKind.Utc) });
    }
}
