# Лабораторная работа № 2

**Тема:** Разработка REST API с использованием контроллеров ASP.NET Core Web API.

**Проект:** [`ProductApi`](../ProductApi)

---

## 1. Постановка задачи

1. Создать проект ASP.NET Core Web API с поддержкой контроллеров.
2. Разобрать структуру проекта и жизненный цикл HTTP-запроса.
3. Реализовать цепочку middleware и пользовательские маршруты.
4. Реализовать контроллер с CRUD-операциями (GET, POST, PUT, DELETE).
5. Обеспечить корректные HTTP-статусы и JSON-ответы.
6. Добавить обработку ошибок и логирование.
7. Дополнить функционал фильтрацией, пагинацией и валидацией.

## 2. Структура проекта

```
ProductApi/
├── Controllers/ProductsController.cs   # CRUD, фильтрация, пагинация
├── Models/Product.cs                   # модель товара + Data Annotations
├── Models/PagedResult.cs               # контейнер постраничного вывода
├── Program.cs                          # конвейер, сервисы, Swagger
├── appsettings.json
└── Properties/launchSettings.json      # http://localhost:5010
```

## 3. Реализация

### Модель данных с валидацией

```csharp
public class Product
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Имя товара обязательно")]
    [StringLength(100, MinimumLength = 2)]
    public string Name { get; set; } = string.Empty;

    [Range(0.01, 1_000_000, ErrorMessage = "Цена должна быть положительной")]
    public decimal Price { get; set; }

    [Required, StringLength(50)]
    public string Category { get; set; } = string.Empty;
}
```

### Маршруты контроллера

| Метод | Маршрут | Назначение |
|---|---|---|
| GET | `/api/products?page=1&pageSize=2&category=Accessories&search=key&sortBy=price&desc=true` | список с фильтрацией, сортировкой и пагинацией |
| GET | `/api/products/{id:int:min(1)}` | товар по Id |
| GET | `/api/products/category/{name}` | товары категории |
| POST | `/api/products` | создание (201 + `Location`) |
| PUT | `/api/products/{id}` | обновление (204) |
| DELETE | `/api/products/{id}` | удаление (204) |

### Ключевые фрагменты

Пагинация и фильтрация:

```csharp
var query = Products.AsEnumerable();
if (!string.IsNullOrWhiteSpace(category))
    query = query.Where(p => p.Category.Equals(category, StringComparison.OrdinalIgnoreCase));
if (!string.IsNullOrWhiteSpace(search))
    query = query.Where(p => p.Name.Contains(search, StringComparison.OrdinalIgnoreCase));

var filtered = query.ToList();
var items = filtered.Skip((page - 1) * pageSize).Take(pageSize).ToList();
return Ok(new PagedResult<Product>(items, page, pageSize, filtered.Count));
```

Создание с корректным статусом и заголовком `Location`:

```csharp
product.Id = Products.Max(p => p.Id) + 1;
Products.Add(product);
return CreatedAtAction(nameof(GetById), new { id = product.Id }, product);
```

### Конвейер обработки запроса (`Program.cs`)

```csharp
// 1. Логирование запросов
app.Use(async (context, next) =>
{
    logger.LogInformation("Запрос: {Method} {Path}", context.Request.Method, context.Request.Path);
    await next();
});

// 2. Глобальная обработка ошибок → RFC 7807 ProblemDetails
app.UseExceptionHandler();

// 3. Демонстрационный middleware «до/после»
app.Use(async (context, next) =>
{
    Console.WriteLine("До следующего middleware");
    await next.Invoke();
    Console.WriteLine("После следующего middleware");
});

app.UseSwagger();
app.UseSwaggerUI();
app.MapControllers();
```

## 4. Запуск и проверка

```bash
dotnet run --project ProductApi
```

Swagger UI: <http://localhost:5010/swagger>

Примеры запросов:

```bash
# Пагинация: первые 2 товара
curl "http://localhost:5010/api/products?page=1&pageSize=2"

# Фильтр по категории
curl "http://localhost:5010/api/products?category=Accessories"

# Поиск + сортировка по цене
curl "http://localhost:5010/api/products?search=a&sortBy=price&desc=true"

# Создание
curl -X POST http://localhost:5010/api/products \
     -H "Content-Type: application/json" \
     -d '{"name":"SSD 1TB","price":110.5,"category":"Storage"}'

# Ошибки валидации (400)
curl -X POST http://localhost:5010/api/products \
     -H "Content-Type: application/json" \
     -d '{"name":"x","price":-1,"category":""}'

# Отсутствующий ресурс (404)
curl -i http://localhost:5010/api/products/999
```

Ожидаемые коды ответа:

| Ситуация | Код |
|---|---|
| Получение списка, товара, категории | 200 OK |
| Создание | 201 Created + `Location` |
| Обновление, удаление | 204 No Content |
| Неверные данные (валидация) | 400 Bad Request |
| Товар/категория не найдены | 404 Not Found |
| Необработанное исключение | 500 + ProblemDetails |

## 5. Выводы

Контроллеры Web API позволяют декларативно описывать CRUD: маршрут задаётся
атрибутами, входные данные валидируются Data Annotations, а результат
возвращается в виде JSON с корректным HTTP-статусом. Пользовательские
маршруты, middleware логирования и глобальный обработчик ошибок делают API
удобным в сопровождении, а Swagger — самодокументируемым.
