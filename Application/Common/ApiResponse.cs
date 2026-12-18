namespace Aligno.Application.Common;

public class PaginationMeta
{
    public int Page { get; set; }
    public int PageSize { get; set; }
    public int TotalItems { get; set; }
    public int TotalPages { get; set; }
}

public class ApiResponse<T>
{
    public bool Success { get; set; } = true;
    public T? Data { get; set; }
    public PaginationMeta? Meta { get; set; }

    public static ApiResponse<T> Ok(T data, PaginationMeta? meta = null) => new()
    {
        Success = true,
        Data = data,
        Meta = meta
    };
}

public class PagedResult<T>
{
    public List<T> Items { get; set; } = [];
    public PaginationMeta Meta { get; set; } = new();

    public static PagedResult<T> Create(List<T> items, int totalItems, int page, int pageSize) => new()
    {
        Items = items,
        Meta = new PaginationMeta
        {
            Page = page,
            PageSize = pageSize,
            TotalItems = totalItems,
            TotalPages = pageSize > 0 ? (int)Math.Ceiling(totalItems / (double)pageSize) : 0
        }
    };
}
