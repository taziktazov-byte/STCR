using System.Reflection;
using System.Text.RegularExpressions;
using CustomerOrderApi.Models;
using Microsoft.AspNetCore.Mvc.Filters;

namespace CustomerOrderApi.Filters;

/// <summary>
/// Фильтр обнаружения подозрительных входных данных (ЛР № 9).
/// Ищет типовые сигнатуры SQL-инъекций и XSS в строковых значениях действия
/// и фиксирует их в логе без подробного раскрытия содержимого.
/// </summary>
public class AttackDetectionFilter : IActionFilter
{
    /// <summary>Максимальная глубина обхода вложенных объектов модели.</summary>
    private const int MaxDepth = 5;

    private static readonly Regex SuspiciousPattern = new(
        @"('|--|;|/\*|\*/|<\s*script|javascript:|onerror\s*=|drop\s+table|union\s+select|exec\s*\()",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly ILogger<AttackDetectionFilter> _logger;

    /// <summary>Создаёт фильтр.</summary>
    public AttackDetectionFilter(ILogger<AttackDetectionFilter> logger) => _logger = logger;

    /// <inheritdoc />
    public void OnActionExecuting(ActionExecutingContext context)
    {
        foreach (var argument in context.ActionArguments)
        {
            foreach (var value in EnumerateStrings(argument.Value))
            {
                if (!SuspiciousPattern.IsMatch(value))
                {
                    continue;
                }

                var sanitized = value.Replace("\r", " ").Replace("\n", " ");
                if (sanitized.Length > 120)
                {
                    sanitized = sanitized[..120] + "...";
                }

                _logger.LogWarning(
                    "Подозрительный ввод в действии {Action} (поле {Argument}): {Value}",
                    context.ActionDescriptor.DisplayName,
                    argument.Key,
                    sanitized);
            }
        }
    }

    /// <inheritdoc />
    public void OnActionExecuted(ActionExecutedContext context)
    {
        // Обработка после выполнения действия не требуется.
    }

    /// <summary>
    /// Рекурсивно перебирает строковые значения объекта/коллекции.
    /// Обходятся только типы моделей приложения: системные типы (в том числе
    /// CancellationToken, HttpContext, потоки и дескрипторы) пропускаются,
    /// чтобы фильтр не выполнял лишнюю работу и не падал на служебных объектах.
    /// </summary>
    private static IEnumerable<string> EnumerateStrings(object? value)
        => EnumerateStrings(value, depth: 0);

    private static IEnumerable<string> EnumerateStrings(object? value, int depth)
    {
        if (value is null || depth > MaxDepth)
        {
            yield break;
        }

        if (value is string text)
        {
            yield return text;
            yield break;
        }

        // Коллекции и словари: обходим элементы (список строк, массив моделей и т. п.).
        if (value is System.Collections.IEnumerable enumerable)
        {
            foreach (var item in enumerable)
            {
                foreach (var nested in EnumerateStrings(item, depth + 1))
                {
                    yield return nested;
                }
            }

            yield break;
        }

        var type = value.GetType();

        // Системные и платформенные типы не разбираем: у них нет пользовательского ввода,
        // а обращение к некоторым свойствам (например, CancellationToken.WaitHandle)
        // может быть дорогим или бросать исключение.
        if (!IsApplicationType(type))
        {
            yield break;
        }

        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetIndexParameters().Length > 0 || !property.CanRead)
            {
                continue;
            }

            object? propertyValue;
            try
            {
                propertyValue = property.GetValue(value);
            }
            catch (TargetInvocationException)
            {
                continue;
            }

            foreach (var nested in EnumerateStrings(propertyValue, depth + 1))
            {
                yield return nested;
            }
        }
    }

    /// <summary>
    /// Проверяет, что тип объявлен в сборке с моделями приложения
    /// (то есть это DTO/команда, пришедшая от клиента, а не системный тип).
    /// </summary>
    private static bool IsApplicationType(Type type)
        => type.Assembly == typeof(Customer).Assembly;
}
