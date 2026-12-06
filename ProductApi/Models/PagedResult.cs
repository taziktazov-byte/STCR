namespace ProductApi.Models;

/// <summary>
/// Универсальный контейнер для постраничного вывода (пагинации).
/// </summary>
/// <typeparam name="T">Тип элемента коллекции.</typeparam>
/// <param name="Items">Элементы текущей страницы.</param>
/// <param name="Page">Номер текущей страницы.</param>
/// <param name="PageSize">Размер страницы.</param>
/// <param name="TotalCount">Общее количество элементов.</param>
public record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    /// <summary>Общее количество страниц при текущем размере страницы.</summary>
    public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);

    /// <summary>Признак наличия следующей страницы.</summary>
    public bool HasNextPage => Page < TotalPages;
}
