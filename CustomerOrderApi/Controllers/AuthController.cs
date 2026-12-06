using CustomerOrderApi.Models;
using CustomerOrderApi.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CustomerOrderApi.Controllers;

/// <summary>
/// Регистрация и вход пользователей с выдачей JWT-токена (ЛР № 5).
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Produces("application/json")]
public class AuthController : ControllerBase
{
    /// <summary>Роль, которая назначается всем новым пользователям.</summary>
    public const string DefaultRole = "User";

    private readonly UserManager<IdentityUser> _userManager;
    private readonly SignInManager<IdentityUser> _signInManager;
    private readonly RoleManager<IdentityRole> _roleManager;
    private readonly ITokenService _tokenService;
    private readonly ILogger<AuthController> _logger;

    /// <summary>Создаёт контроллер аутентификации.</summary>
    public AuthController(
        UserManager<IdentityUser> userManager,
        SignInManager<IdentityUser> signInManager,
        RoleManager<IdentityRole> roleManager,
        ITokenService tokenService,
        ILogger<AuthController> logger)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _roleManager = roleManager;
        _tokenService = tokenService;
        _logger = logger;
    }

    /// <summary>
    /// Зарегистрировать нового пользователя (роль User).
    /// </summary>
    /// <remarks>
    /// Пример: { "email": "user@example.com", "password": "User123!" }
    /// </remarks>
    /// <response code="200">Пользователь создан.</response>
    /// <response code="400">Ошибки валидации / пароль не соответствует политике.</response>
    [HttpPost("register")]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Register([FromBody] RegisterRequest model)
    {
        var existing = await _userManager.FindByEmailAsync(model.Email);
        if (existing is not null)
        {
            return BadRequest(new { message = "Пользователь с таким email уже существует" });
        }

        var user = new IdentityUser
        {
            UserName = model.Email,
            Email = model.Email,
            EmailConfirmed = true
        };

        var result = await _userManager.CreateAsync(user, model.Password);
        if (!result.Succeeded)
        {
            return BadRequest(new
            {
                message = "Не удалось создать пользователя",
                errors = result.Errors.Select(e => e.Description)
            });
        }

        if (!await _roleManager.RoleExistsAsync(DefaultRole))
        {
            await _roleManager.CreateAsync(new IdentityRole(DefaultRole));
        }

        await _userManager.AddToRoleAsync(user, DefaultRole);

        _logger.LogInformation("Зарегистрирован пользователь {Email}", model.Email);
        return Ok(new { message = "User created successfully", userId = user.Id, email = user.Email });
    }

    /// <summary>
    /// Войти и получить JWT-токен.
    /// </summary>
    /// <remarks>
    /// Пример: { "email": "admin@example.com", "password": "Admin123!" }
    /// </remarks>
    /// <response code="200">Токен и данные пользователя.</response>
    /// <response code="401">Неверный email или пароль.</response>
    [HttpPost("login")]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login([FromBody] LoginRequest model)
    {
        var user = await _userManager.FindByEmailAsync(model.Email);
        if (user is null)
        {
            _logger.LogWarning("Попытка входа с несуществующим email {Email}", model.Email);
            return Unauthorized(new { message = "Неверный email или пароль" });
        }

        var signIn = await _signInManager.CheckPasswordSignInAsync(user, model.Password, lockoutOnFailure: true);
        if (!signIn.Succeeded)
        {
            _logger.LogWarning("Неудачная попытка входа пользователя {Email}", model.Email);
            return Unauthorized(new { message = "Неверный email или пароль" });
        }

        var roles = await _userManager.GetRolesAsync(user);
        var (token, expiresAt) = _tokenService.CreateToken(user, roles);

        return Ok(new AuthResponse
        {
            Token = token,
            UserId = user.Id,
            Email = user.Email ?? model.Email,
            Roles = roles.ToArray(),
            ExpiresAtUtc = expiresAt
        });
    }

    /// <summary>
    /// Список зарегистрированных пользователей — только для администратора.
    /// Удобно для тестирования чата (ЛР № 8).
    /// </summary>
    [HttpGet("users")]
    [Microsoft.AspNetCore.Authorization.Authorize(Roles = "Admin")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public IActionResult GetUsers()
    {
        var users = _userManager.Users
            .OrderBy(u => u.Email)
            .Select(u => new { u.Id, u.Email, u.UserName })
            .ToList();

        return Ok(users);
    }
}
