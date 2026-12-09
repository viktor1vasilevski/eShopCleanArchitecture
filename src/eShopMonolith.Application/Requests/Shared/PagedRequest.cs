namespace eShopMonolith.Application.Requests.Shared;

/// <summary>Out-of-range values are clamped instead of rejected.</summary>
public record PagedRequest
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    /// <summary>
    /// Small enough that <see cref="Skip"/> never overflows: <c>?page=2147483647</c> would make it negative (a 500).
    /// </summary>
    public const int MaxPage = 100_000;

    public int Page
    {
        get;
        init => field = Math.Clamp(value, 1, MaxPage);
    } = 1;

    public int PageSize
    {
        get;
        init => field = Math.Clamp(value, 1, MaxPageSize);
    } = DefaultPageSize;

    /// <summary>Blank means no filter.</summary>
    public string? Search
    {
        get;
        init => field = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    public int Skip => (Page - 1) * PageSize;
}
