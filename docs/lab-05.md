# Лабораторная работа № 5

**Тема:** Реализация регистрации и входа пользователя с использованием ASP.NET Identity и JWT-аутентификации.

**Проект:** [`CustomerOrderApi`](../CustomerOrderApi)

---

## 1. Постановка задачи

1. Подключить ASP.NET Identity и хранить пользователей/роли в SQL Server через EF Core.
2. Настроить JWT-аутентификацию.
3. Реализовать регистрацию и вход с выдачей токена.
4. Автоматически создать роли `Admin` и `User` и встроенного администратора.
5. Защитить маршруты атрибутом `[Authorize]` и ролями.

## 2. Пакеты

```xml
<PackageReference Include="Microsoft.AspNetCore.Identity.EntityFrameworkCore" Version="8.0.8" />
<PackageReference Include="Microsoft.AspNetCore.Authentication.JwtBearer" Version="8.0.8" />
```

> Пакет `System.IdentityModel.Tokens.Jwt` отдельно не нужен — он приходит
> транзитивно с `JwtBearer`, и классы `JwtSecurityTokenHandler` доступны.

## 3. Контекст и настройки

`AppDbContext` наследуется от `IdentityDbContext<IdentityUser>` (см. ЛР № 4).

`appsettings.json`:

```json
{
  "Jwt": {
    "Key": "SuperSecretKeyForDevDontUseInProd12345",
    "Issuer": "CustomerOrderApi",
    "Audience": "CustomerOrderApiClients",
    "ExpiresInMinutes": 500
  },
  "Admin": {
    "Email": "admin@example.com",
    "Password": "Admin123!"
  }
}
```

## 4. Регистрация сервисов (`Program.cs`)

```csharp
builder.Services.AddIdentity<IdentityUser, IdentityRole>(options =>
{
    options.Password.RequireDigit = true;
    options.Password.RequireLowercase = true;
    options.Password.RequiredLength = 6;
    options.User.RequireUniqueEmail = true;

    // Защита от перебора паролей (см. ЛР № 9)
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
})
.AddEntityFrameworkStores<AppDbContext>()
.AddDefaultTokenProviders();

var jwtOptions = builder.Configuration.GetSection("Jwt").Get<JwtOptions>()!;

builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidAudience = jwtOptions.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.Key)),
            ClockSkew = TimeSpan.FromMinutes(1)
        };

        // SignalR передаёт токен в query-строке (ЛР № 8)
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var token = context.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(token) && context.Request.Path.StartsWithSegments("/chatHub"))
                    context.Token = token;
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization();
builder.Services.AddScoped<ITokenService, TokenService>();
```

## 5. Сервис генерации токенов

`Services/TokenService.cs`:

```csharp
public (string Token, DateTime ExpiresAtUtc) CreateToken(IdentityUser user, IEnumerable<string> roles)
{
    var expiresAt = DateTime.UtcNow.AddMinutes(_options.ExpiresInMinutes);

    var claims = new List<Claim>
    {
        new(JwtRegisteredClaimNames.Sub, user.Id),
        new(ClaimTypes.NameIdentifier, user.Id),
        new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
        new(ClaimTypes.Name, user.UserName ?? "user"),
        new(ClaimTypes.Email, user.Email ?? string.Empty),
        new(JwtRegisteredClaimNames.Email, user.Email ?? string.Empty)
    };

    foreach (var role in roles.Distinct())
        claims.Add(new Claim(ClaimTypes.Role, role));

    var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.Key));
    var token = new JwtSecurityToken(
        issuer: _options.Issuer,
        audience: _options.Audience,
        claims: claims,
        notBefore: DateTime.UtcNow,
        expires: expiresAt,
        signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

    return (new JwtSecurityTokenHandler().WriteToken(token), expiresAt);
}
```

## 6. Контроллер аутентификации

`Controllers/AuthController.cs`:

| Метод | Маршрут | Описание |
|---|---|---|
| POST | `/api/auth/register` | создание пользователя + назначение роли `User` |
| POST | `/api/auth/login` | проверка пароля и выдача JWT |
| GET | `/api/auth/users` | список пользователей (только `Admin`) |

Фрагменты:

```csharp
[HttpPost("register")]
[EnableRateLimiting("auth")]          // ЛР № 9: 5 попыток / 10 секунд
public async Task<IActionResult> Register([FromBody] RegisterRequest model)
{
    var user = new IdentityUser { UserName = model.Email, Email = model.Email, EmailConfirmed = true };
    var result = await _userManager.CreateAsync(user, model.Password);
    if (!result.Succeeded)
        return BadRequest(new { message = "Не удалось создать пользователя",
                                errors = result.Errors.Select(e => e.Description) });

    await _userManager.AddToRoleAsync(user, "User");
    return Ok(new { message = "User created successfully", userId = user.Id, email = user.Email });
}

[HttpPost("login")]
public async Task<IActionResult> Login([FromBody] LoginRequest model)
{
    var user = await _userManager.FindByEmailAsync(model.Email);
    if (user is null) return Unauthorized(new { message = "Неверный email или пароль" });

    var signIn = await _signInManager.CheckPasswordSignInAsync(user, model.Password, lockoutOnFailure: true);
    if (!signIn.Succeeded) return Unauthorized(new { message = "Неверный email или пароль" });

    var roles = await _userManager.GetRolesAsync(user);
    var (token, expiresAt) = _tokenService.CreateToken(user, roles);

    return Ok(new AuthResponse { Token = token, UserId = user.Id, Email = user.Email!,
                                 Roles = roles.ToArray(), ExpiresAtUtc = expiresAt });
}
```

## 7. Автоматическое создание ролей и администратора

`Data/IdentitySeeder.cs` вызывается после применения миграций
(`DatabaseMigrationService`), чтобы не обращаться к ещё не созданным таблицам:

```csharp
foreach (var role in new[] { "Admin", "User" })
    if (!await roleManager.RoleExistsAsync(role))
        await roleManager.CreateAsync(new IdentityRole(role));

var admin = await userManager.FindByEmailAsync(adminEmail);
if (admin is null)
{
    admin = new IdentityUser { UserName = adminEmail, Email = adminEmail, EmailConfirmed = true };
    await userManager.CreateAsync(admin, adminPassword);
}
await userManager.AddToRoleAsync(admin, "Admin");
```

Учётные данные по умолчанию: **admin@example.com / Admin123!**
(переопределяются секцией `Admin` или переменными `Admin__Email`, `Admin__Password`).

## 8. Защита маршрутов

`Controllers/SecureController.cs`:

```csharp
[Authorize]
[ApiController]
[Route("api/[controller]")]
public class SecureController : ControllerBase
{
    [HttpGet("profile")]                          // любой авторизованный
    public IActionResult Profile() => Ok(new
    {
        userId = User.FindFirstValue(ClaimTypes.NameIdentifier),
        email  = User.FindFirstValue(ClaimTypes.Email),
        roles  = User.FindAll(ClaimTypes.Role).Select(c => c.Value)
    });

    [Authorize(Roles = "Admin")]                  // только администратор
    [HttpGet("adminonly")]
    public IActionResult AdminOnly() => Ok(new { message = "Only Admins can access this endpoint" });

    [Authorize(Roles = "User")]                   // только обычный пользователь
    [HttpGet("useronly")]
    public IActionResult UserOnly() => Ok(new { message = "Only Users can access this endpoint" });
}
```

## 9. Проверка

```bash
# 1. Регистрация
curl -X POST http://localhost:5020/api/auth/register \
     -H "Content-Type: application/json" \
     -d '{"email":"user@example.com","password":"User123!"}'

# 2. Вход администратора → получаем JWT
curl -X POST http://localhost:5020/api/auth/login \
     -H "Content-Type: application/json" \
     -d '{"email":"admin@example.com","password":"Admin123!"}'
# {"token":"eyJhbGciOi...","userId":"...","email":"admin@example.com","roles":["Admin"],...}

# 3. Без токена — 401
curl -i http://localhost:5020/api/secure/profile

# 4. С токеном — 200 и данные профиля
TOKEN="вставьте_токен"
curl http://localhost:5020/api/secure/profile -H "Authorization: Bearer $TOKEN"

# 5. Проверка ролей
curl http://localhost:5020/api/secure/adminonly -H "Authorization: Bearer $TOKEN"   # 200
# обычный пользователь: 403 Forbidden
```

В Swagger UI нажмите **Authorize** и введите `Bearer {токен}` — после этого
защищённые методы можно вызывать прямо из документации.

## 10. Выводы

ASP.NET Identity обеспечивает хранение пользователей и ролей, политику
паролей и блокировку при переборе. JWT позволяет клиенту передавать
подписанный токен в заголовке `Authorization`, а атрибуты `[Authorize]`
и `[Authorize(Roles = "...")]` декларативно ограничивают доступ к методам.
