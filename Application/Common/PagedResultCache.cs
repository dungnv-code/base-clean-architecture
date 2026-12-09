#nullable disable

namespace Application.Common;

public class PagedResultCache<T>
{
    public List<T> Items { get; set; } = new();
    public int Total { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }

    public PagedResultCache() { }
    public PagedResultCache(List<T> items, int total, int page, int pageSize)
    {
        Items = items; Total = total; Page = page; PageSize = pageSize;
    }
}
