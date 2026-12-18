namespace ItTaskSystem.Application.Common.Models;

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);

public class PageQuery
{
    private const int MaxPageSize = 200;

    public int Page { get; set; } = 1;

    public int PageSize { get; set; } = 20;

    public int SafePage => Page < 1 ? 1 : Page;

    public int SafePageSize => PageSize < 1 ? 20 : Math.Min(PageSize, MaxPageSize);

    public int Skip => (SafePage - 1) * SafePageSize;
}
