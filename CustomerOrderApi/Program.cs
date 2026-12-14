// ============================================================================
//  Лабораторные работы № 3–10
//  Проект CustomerOrderApi — сквозной пример для всех работ:
//    ЛР 3 — маршрутизация, middleware (логирование, ошибки, тайминг);
//    ЛР 4 — EF Core, миграции, CRUD в SQL Server;
//    ЛР 5 — ASP.NET Identity + JWT;
//    ЛР 6 — Swagger + вызов внешнего API через HttpClient;
//    ЛР 7 — асинхронность + BackgroundService и IMemoryCache;
//    ЛР 8 — SignalR-чат с комнатами и приватными сообщениями;
//    ЛР 9 — защита от SQL-инъекций, XSS, CSRF; Data Annotations, фильтры,
//            глобальная обработка ошибок, rate limiting, маскирование логов;
//    ЛР 10 — Docker + Docker Compose (см. Dockerfile и docker-compose.yml).
//
//  Запуск:            dotnet run --project CustomerOrderApi
//  Swagger:           http://localhost:5020/swagger
//  Чат (SignalR):     http://localhost:5020/chat.html
// ============================================================================

using System.Text;
using System.Threading.RateLimiting;
using CustomerOrderApi.Configuration;
using CustomerOrderApi.Data;
using CustomerOrderApi.Filters;
using CustomerOrderApi.Hubs;
using CustomerOrderApi.Middleware;
using CustomerOrderApi.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

// ---------------------------------------------------------------------------
// 1. Подключение к базе данных (ЛР № 4, № 5, № 8)
// ---------------------------------------------------------------------------
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Не задана строка подключения ConnectionStrings:DefaultConnection");

builder.Services.AddDbContext<AppDbContext>(options =>
{
    options.UseSqlServer(connectionString, sql =>
    {
        // Повторные попытки при временной недоступности SQL Server
        // (важно при старте контейнеров docker compose).
        sql.EnableRetryOnFailure(5, TimeSpan.FromSeconds(5), null);
    });
});

// ---------------------------------------------------------------------------
// 2. ASP.NET Identity (ЛР № 5)
// ---------------------------------------------------------------------------
builder.Services.AddIdentity<IdentityUser, IdentityRole>(options =>
{
    options.Password.RequireDigit = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireUppercase = false;
    options.Password.RequireNonAlphanumeric = false;
    options.Password.RequiredLength = 6;
    options.User.RequireUniqueEmail = true;

    // Защита от перебора паролей: блокировка после 5 неудачных попыток.
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
})
.AddEntityFrameworkStores<AppDbContext>()
.AddDefaultTokenProviders();

// ---------------------------------------------------------------------------
// 3. JWT-аутентификация (ЛР № 5)
// ---------------------------------------------------------------------------
builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection(JwtOptions.SectionName));
var jwtOptions = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>()
                 ?? new JwtOptions();

if (string.IsNullOrWhiteSpace(jwtOptions.Key) || Encoding.UTF8.GetByteCount(jwtOptions.Key) < 32)
{
    throw new InvalidOperationException(
        "Секция Jwt:Key отсутствует или короче 32 символов. Укажите значение в appsettings.Development.json / .env.");
}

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

        // SignalR передаёт токен в query-строке (WebSocket не умеет заголовки).
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                var path = context.HttpContext.Request.Path;
                if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/chatHub"))
                {
                    context.Token = accessToken;
                }

                return Task.CompletedTask;
            },
            OnAuthenticationFailed = context =>
            {
                context.HttpContext.RequestServices
                    .GetRequiredService<ILogger<Program>>()
                    .LogWarning("Ошибка аутентификации: {Message}", context.Exception.Message);
                return Task.CompletedTask;
            },
            OnTokenValidated = context =>
            {
                var email = context.Principal?.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value;
                context.HttpContext.RequestServices
                    .GetRequiredService<ILogger<Program>>()
                    .LogDebug("Успешная аутентификация пользователя {Email}", email);
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization();

// CSRF: антифорджери-сервисы (ЛР № 9). Используются, если приложение начнёт
// принимать данные из HTML-форм с cookie-аутентификацией.
builder.Services.AddAntiforgery(options => options.HeaderName = "X-CSRF-TOKEN");

// ---------------------------------------------------------------------------
// 4. MVC + фильтры + Swagger (ЛР № 2, № 6, № 9)
// ---------------------------------------------------------------------------
builder.Services.AddControllers(options =>
    {
        // Глобальный фильтр валидации модели (ЛР № 9).
        options.Filters.Add<ValidateModelAttribute>();
        // Глобальный фильтр обнаружения подозрительного ввода (ЛР № 9).
        options.Filters.Add<AttackDetectionFilter>();
    })
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
        options.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
    })
    .ConfigureApiBehaviorOptions(options =>
    {
        // Автоматическая валидация [ApiController] отключена, потому что
        // её заменяет глобальный фильтр ValidateModelAttribute (ЛР № 9):
        // он возвращает ValidationProblemDetails в едином формате.
        options.SuppressModelStateInvalidFilter = true;

        // Единый ответ на некорректную привязку модели.
        options.InvalidModelStateResponseFactory = context =>
        {
            var problem = new Microsoft.AspNetCore.Mvc.ValidationProblemDetails(context.ModelState)
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Некорректные входные данные",
                Instance = context.HttpContext.Request.Path
            };
            return new Microsoft.AspNetCore.Mvc.BadRequestObjectResult(problem);
        };
    });

builder.Services.AddProblemDetails();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Customer Order API",
        Version = "v1",
        Description = "API для управления клиентами и заказами с поддержкой JWT-аутентификации, " +
                      "курсов валют, фонового кеширования и чата (SignalR).",
        Contact = new OpenApiContact
        {
            Name = "Разработчик API",
            Email = "developer@example.com"
        },
        License = new OpenApiLicense { Name = "Учебный проект ПолесГУ" }
    });

    // XML-комментарии из кода (включается в .csproj: GenerateDocumentationFile).
    var xmlFile = $"{System.Reflection.Assembly.GetExecutingAssembly().GetName().Name}.xml";
    var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
    if (File.Exists(xmlPath))
    {
        options.IncludeXmlComments(xmlPath, includeControllerXmlComments: true);
    }
    else
    {
        // В Docker-образе XML-файл может отсутствовать (если не включена генерация) —
        // Swagger продолжит работать без комментариев.
        Console.WriteLine($"[Swagger] XML-документация не найдена: {xmlPath}");
    }

    // Авторизация по Bearer-токену в Swagger UI.
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        In = ParameterLocation.Header,
        Description = "Введите JWT-токен в формате: Bearer {токен}",
        Name = "Authorization",
        Type = SecuritySchemeType.ApiKey,
        Scheme = "Bearer"
    });

    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });
});

// ---------------------------------------------------------------------------
// 5. Сервисы приложения
// ---------------------------------------------------------------------------
builder.Services.AddScoped<ITokenService, TokenService>();
builder.Services.AddScoped<IMessageSanitizer, MessageSanitizer>();
builder.Services.AddSingleton<ChatConnectionRegistry>();
builder.Services.AddSignalR(options =>
{
    options.MaximumReceiveMessageSize = 32 * 1024;
    options.EnableDetailedErrors = builder.Environment.IsDevelopment();
});

// Курсы валют: HttpClient + кэш + фоновый сервис (ЛР № 6–7).
builder.Services.Configure<CurrencyWorkerOptions>(builder.Configuration.GetSection("Currency"));
var currencyOptions = builder.Configuration.GetSection("Currency").Get<CurrencyWorkerOptions>()
                      ?? new CurrencyWorkerOptions();

builder.Services.AddHttpClient(CurrencyService.HttpClientName, client =>
{
    client.BaseAddress = new Uri(currencyOptions.BaseUrl);
    client.Timeout = TimeSpan.FromSeconds(Math.Max(5, currencyOptions.TimeoutSeconds));
    client.DefaultRequestHeaders.Add("Accept", "application/json");
    client.DefaultRequestHeaders.Add("User-Agent", "CustomerOrderApi/1.0 (student lab)");
});
builder.Services.AddScoped<ICurrencyService, CurrencyService>();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<CurrencyRatesCache>();
builder.Services.AddHostedService<CurrencyBackgroundService>();

// ---------------------------------------------------------------------------
// 6. Ограничение частоты запросов (ЛР № 9)
// ---------------------------------------------------------------------------
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    // Общий лимит для API: 60 запросов в минуту с одного IP.
    options.AddPolicy("api", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 60,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));

    // Жёсткий лимит для аутентификации: 5 попыток за 10 секунд.
    options.AddPolicy("auth", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromSeconds(10),
                QueueLimit = 0,
                AutoReplenishment = true
            }));

    // Глобальный лимит — 300 запросов в минуту на IP.
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 300,
                Window = TimeSpan.FromMinutes(1),
                AutoReplenishment = true
            }));
});

// ---------------------------------------------------------------------------
// 7. CORS для клиентских приложений (например, Swagger/страница чата на другом порту)
// ---------------------------------------------------------------------------
builder.Services.AddCors(options =>
{
    options.AddPolicy("Frontend", policy =>
    {
        policy.WithOrigins(
                builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
                ?? new[] { "http://localhost:5020", "https://localhost:5021", "http://localhost:3000" })
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

// Проверки состояния приложения (используются в Docker/оркестраторах).
// Проверка БД реализована собственным IHealthCheck (без внешних пакетов).
builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("database", tags: new[] { "db", "ready" });

// Неблокирующая миграция БД при старте (ЛР № 4, № 10).
builder.Services.AddHostedService<DatabaseMigrationService>();

var app = builder.Build();

// ---------------------------------------------------------------------------
// 9. Конвейер обработки запросов (порядок критичен!)
// ---------------------------------------------------------------------------
// 1) Обработка ошибок — первым, чтобы поймать всё.
app.UseMiddleware<ErrorHandlingMiddleware>();
// 2) Логирование запросов.
app.UseMiddleware<LoggingMiddleware>();
// 3) Измерение времени выполнения.
app.UseMiddleware<TimingMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "CustomerOrderApi v1");
        options.SwaggerEndpoint("http://localhost:5010/swagger/v1/swagger.json", "ProductApi v1");
        options.InjectStylesheet("/swagger-lab-panel.css");
        options.InjectJavascript("/swagger-lab-panel.js");
        options.RoutePrefix = "swagger";
        options.DisplayRequestDuration();
    });
}

app.UseStaticFiles();

// Маршрутизация (ЛР № 3).
app.UseRouting();

// CORS — после UseRouting, чтобы учитывались метаданные конечной точки.
app.UseCors("Frontend");

// Ограничение частоты запросов (ЛР № 9). Middleware обязательно подключать
// ПОСЛЕ UseRouting: политики [EnableRateLimiting("...")] хранятся в метаданных
// конечной точки, а до маршрутизации конечная точка ещё не определена.
app.UseRateLimiter();

// Аутентификация и авторизация (ЛР № 5), антифорджери (ЛР № 9).
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapControllers();
app.MapHub<ChatHub>("/chatHub");
app.MapHealthChecks("/health");

// Тестовые маршруты, как в методических указаниях.
app.MapGet("/status", () => Results.Ok(new { status = "API is running", utc = DateTime.UtcNow }));

// Диагностика конфигурации без раскрытия секретов (полезно при настройке Docker).
app.MapGet("/status/config", () => Results.Ok(new
{
    environment = app.Environment.EnvironmentName,
    database = Sanitize(app.Configuration.GetConnectionString("DefaultConnection")),
    jwtIssuer = app.Configuration["Jwt:Issuer"],
    currencyIntervalSeconds = app.Configuration.GetValue<int>("Currency:RefreshIntervalSeconds"),
    adminEmail = app.Configuration["Admin:Email"]
}));

app.MapGet("/", () => Results.Redirect("/swagger"));

app.Run();

/// <summary>Скрывает пароль в строке подключения перед выдачей в диагностику (ЛР № 9).</summary>
static string? Sanitize(string? connectionString)
{
    if (string.IsNullOrWhiteSpace(connectionString))
    {
        return connectionString;
    }

    // Маскируем пароль без регулярных выражений: ищем пары
    // "Password=..." / "Pwd=..." (до ближайшей точки с запятой).
    var pairs = connectionString.Split(';');
    for (var i = 0; i < pairs.Length; i++)
    {
        var pair = pairs[i];
        var separator = pair.IndexOf('=');
        if (separator <= 0)
        {
            continue;
        }

        var key = pair[..separator].Trim();
        if (key.Equals("Password", StringComparison.OrdinalIgnoreCase)
            || key.Equals("Pwd", StringComparison.OrdinalIgnoreCase))
        {
            pairs[i] = $"{key}=***";
        }
    }

    return string.Join(';', pairs);
}

