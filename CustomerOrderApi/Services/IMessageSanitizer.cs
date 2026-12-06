namespace CustomerOrderApi.Services;

/// <summary>
/// Санитизация пользовательских строк перед записью в БД и выдачей клиенту (ЛР № 9).
/// </summary>
public interface IMessageSanitizer
{
    /// <summary>
    /// Удаляет потенциально опасные фрагменты HTML/JavaScript, ограничивает длину
    /// и нормализует пробелы. Возвращает безопасную для хранения строку.
    /// </summary>
    /// <param name="input">Исходная строка.</param>
    /// <param name="maxLength">Максимальная длина результата.</param>
    string Sanitize(string? input, int maxLength = 4000);

    /// <summary>Возвращает true, если строка содержит признаки XSS/SQL-инъекции.</summary>
    bool IsSuspicious(string? input);
}
