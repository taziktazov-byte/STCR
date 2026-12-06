using System.Net;
using System.Text.RegularExpressions;

namespace CustomerOrderApi.Services;

/// <summary>
/// Реализация санитизации строк (ЛР № 9).
/// Используется для сообщений чата и поисковых запросов.
/// </summary>
public partial class MessageSanitizer : IMessageSanitizer
{
    /// <summary>Максимальная длина сообщения по умолчанию.</summary>
    public const int DefaultMaxLength = 4000;

    [GeneratedRegex(@"<\s*(script|iframe|object|embed|style|link|meta)[^>]*>.*?<\s*/\s*\1\s*>",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled)]
    private static partial Regex BlockTagsRegex();

    [GeneratedRegex(@"<\s*/?\s*[a-z][^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex AnyTagRegex();

    [GeneratedRegex(@"(javascript|vbscript|data)\s*:", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex DangerousSchemeRegex();

    [GeneratedRegex(@"on[a-z]+\s*=", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex InlineHandlerRegex();

    [GeneratedRegex(@"['""]\s*(or|and)\s*['""0-9]", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex SqlInjectionRegex();

    [GeneratedRegex(@"(--|/\*|\*/|;\s*drop\s|union\s+select|exec\s*\()", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex SqlKeywordRegex();

    /// <inheritdoc />
    public string Sanitize(string? input, int maxLength = DefaultMaxLength)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return string.Empty;
        }

        var result = input;

        // 1. Полностью вырезаем опасные парные теги вместе с содержимым.
        result = BlockTagsRegex().Replace(result, string.Empty);

        // 2. Убираем любые оставшиеся HTML-теги.
        result = AnyTagRegex().Replace(result, string.Empty);

        // 3. Убираем javascript:/vbscript:/data: схемы и inline-обработчики.
        result = DangerousSchemeRegex().Replace(result, string.Empty);
        result = InlineHandlerRegex().Replace(result, string.Empty);

        // 4. Нормализуем пробелы (в том числе HTML-сущности &nbsp;) и обрезаем длину.
        result = WebUtility.HtmlDecode(result).Trim();
        if (result.Length > maxLength)
        {
            result = result[..maxLength];
        }

        return result;
    }

    /// <inheritdoc />
    public bool IsSuspicious(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        return AnyTagRegex().IsMatch(input)
               || DangerousSchemeRegex().IsMatch(input)
               || InlineHandlerRegex().IsMatch(input)
               || SqlInjectionRegex().IsMatch(input)
               || SqlKeywordRegex().IsMatch(input);
    }
}
