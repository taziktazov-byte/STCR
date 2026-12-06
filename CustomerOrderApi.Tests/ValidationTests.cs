using System.ComponentModel.DataAnnotations;
using CustomerOrderApi.Models;
using Xunit;

namespace CustomerOrderApi.Tests;

/// <summary>
/// Тесты Data Annotations моделей (ЛР № 9).
/// </summary>
public class ValidationTests
{
    private static List<ValidationResult> Validate(object model)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(model, new ValidationContext(model), results, validateAllProperties: true);
        return results;
    }

    [Fact]
    public void Customer_ValidModel_HasNoErrors()
    {
        var customer = new Customer { Name = "Иван", Email = "ivan@example.com", Phone = "+375291234567" };

        Assert.Empty(Validate(customer));
    }

    [Theory]
    [InlineData("", "ivan@example.com")]
    [InlineData("Иван", "not-an-email")]
    [InlineData("Иван", "ivan@example.com")]
    public void Customer_InvalidEmail_IsRejected(string name, string email)
    {
        var customer = new Customer { Name = name, Email = email };

        var errors = Validate(customer);

        // Для корректного email и непустого имени ошибок быть не должно,
        // поэтому проверяем только заведомо неверные комбинации.
        if (email == "ivan@example.com" && name == "Иван")
        {
            Assert.Empty(errors);
        }
        else
        {
            Assert.NotEmpty(errors);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public void Order_NonPositiveAmount_IsRejected(decimal amount)
    {
        var order = new Order { CustomerId = 1, Product = "Товар", Amount = amount, CreatedAt = DateTime.UtcNow };

        var errors = Validate(order);

        Assert.Contains(errors, e => e.MemberNames.Contains(nameof(Order.Amount)));
    }

    [Fact]
    public void RegisterRequest_ShortPassword_IsRejected()
    {
        var model = new RegisterRequest { Email = "user@example.com", Password = "123" };

        var errors = Validate(model);

        Assert.Contains(errors, e => e.MemberNames.Contains(nameof(RegisterRequest.Password)));
    }

    [Fact]
    public void Order_TooLongProductName_IsRejected()
    {
        var order = new Order
        {
            CustomerId = 1,
            Product = new string('X', 200),
            Amount = 10,
            CreatedAt = DateTime.UtcNow
        };

        Assert.NotEmpty(Validate(order));
    }
}
