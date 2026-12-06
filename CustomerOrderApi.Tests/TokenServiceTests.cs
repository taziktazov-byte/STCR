using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using CustomerOrderApi.Configuration;
using CustomerOrderApi.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace CustomerOrderApi.Tests;

/// <summary>
/// Тесты генерации и проверки JWT-токенов (ЛР № 5).
/// </summary>
public class TokenServiceTests
{
    private static TokenService CreateService(int expiresInMinutes = 60) => new(
        Options.Create(new JwtOptions
        {
            Key = "TestKey_With_At_Least_32_Characters_1234567890",
            Issuer = "CustomerOrderApi.Tests",
            Audience = "Tests",
            ExpiresInMinutes = expiresInMinutes
        }),
        NullLogger<TokenService>.Instance);

    [Fact]
    public void CreateToken_ContainsUserClaims()
    {
        var service = CreateService();
        var user = new IdentityUser { Id = "user-1", Email = "test@example.com", UserName = "test@example.com" };

        var (token, expiresAt) = service.CreateToken(user, new[] { "User", "Admin" });

        Assert.False(string.IsNullOrWhiteSpace(token));
        Assert.True(expiresAt > DateTime.UtcNow);
        Assert.True(expiresAt <= DateTime.UtcNow.AddMinutes(61));
    }

    [Fact]
    public void CreatedToken_IsValidatedSuccessfully()
    {
        var service = CreateService();
        var user = new IdentityUser { Id = "user-1", Email = "test@example.com", UserName = "test@example.com" };

        var (token, _) = service.CreateToken(user, new[] { "Admin" });
        var principal = service.ValidateToken(token);

        Assert.NotNull(principal);
        Assert.Equal("user-1", principal!.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.Equal("test@example.com", principal.FindFirstValue(ClaimTypes.Email));
        Assert.Contains(principal.FindAll(ClaimTypes.Role), c => c.Value == "Admin");
    }

    [Fact]
    public void TokenWithDifferentKey_FailsValidation()
    {
        var service = CreateService();
        var otherService = new TokenService(
            Options.Create(new JwtOptions
            {
                Key = "AnotherKey_With_At_Least_32_Characters_0987654321",
                Issuer = "CustomerOrderApi.Tests",
                Audience = "Tests",
                ExpiresInMinutes = 60
            }),
            NullLogger<TokenService>.Instance);

        var user = new IdentityUser { Id = "user-1", Email = "test@example.com" };
        var (token, _) = service.CreateToken(user, Array.Empty<string>());

        Assert.Null(otherService.ValidateToken(token));
    }

    [Fact]
    public void Token_ContainsStandardJwtHeader()
    {
        var service = CreateService();
        var user = new IdentityUser { Id = "user-42", Email = "jwt@example.com" };

        var (token, _) = service.CreateToken(user, Array.Empty<string>());
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);

        Assert.Equal("CustomerOrderApi.Tests", jwt.Issuer);
        Assert.Contains("Tests", jwt.Audiences);
        Assert.Contains(jwt.Claims, c => c.Type == JwtRegisteredClaimNames.Sub && c.Value == "user-42");
    }

    [Fact]
    public void ShortKey_Throws()
    {
        Assert.Throws<InvalidOperationException>(() =>
            new TokenService(
                Options.Create(new JwtOptions { Key = "short", Issuer = "i", Audience = "a" }),
                NullLogger<TokenService>.Instance));
    }
}
