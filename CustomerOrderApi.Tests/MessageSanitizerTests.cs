using CustomerOrderApi.Services;
using Xunit;

namespace CustomerOrderApi.Tests;

/// <summary>
/// Тесты санитизации пользовательского ввода (ЛР № 9).
/// </summary>
public class MessageSanitizerTests
{
    private readonly MessageSanitizer _sanitizer = new();

    [Theory]
    [InlineData("<script>alert('xss')</script>")]
    [InlineData("<img src=x onerror=alert(1)>")]
    [InlineData("<IFRAME src=\"javascript:alert(1)\"></IFRAME>")]
    [InlineData("<a href=\"javascript:evil()\">link</a>")]
    public void Sanitize_RemovesHtmlAndScripts(string input)
    {
        var result = _sanitizer.Sanitize(input);

        Assert.DoesNotContain("<", result);
        Assert.DoesNotContain(">", result);
        Assert.DoesNotContain("script", result, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("javascript:", result, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Sanitize_KeepsPlainText()
    {
        var result = _sanitizer.Sanitize("  Привет, как дела?  ");

        Assert.Equal("Привет, как дела?", result);
    }

    [Fact]
    public void Sanitize_KeepsMathSymbolsInPlainText()
    {
        var result = _sanitizer.Sanitize("5 > 3 & 2 < 4");

        Assert.Equal("5 > 3 & 2 < 4", result);
    }

    [Fact]
    public void Sanitize_DecodesHtmlEntities()
    {
        var result = _sanitizer.Sanitize("Tom &amp; Jerry");

        Assert.Equal("Tom & Jerry", result);
    }

    [Fact]
    public void Sanitize_TruncatesLongMessages()
    {
        var result = _sanitizer.Sanitize(new string('a', 5000), maxLength: 4000);

        Assert.Equal(4000, result.Length);
    }

    [Theory]
    [InlineData("1' OR '1'='1", true)]
    [InlineData("'; DROP TABLE Customers; --", true)]
    [InlineData("<script>alert(1)</script>", true)]
    [InlineData("onerror=alert(1)", true)]
    [InlineData("Обычный текст сообщения", false)]
    public void IsSuspicious_DetectsAttackPatterns(string input, bool expected)
    {
        Assert.Equal(expected, _sanitizer.IsSuspicious(input));
    }
}
