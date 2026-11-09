namespace eShopMonolith.Application.Requests.Shared;

/// <summary>Page number and size for a list. Out-of-range values are clamped instead of rejected.</summary>
public record PagedRequest
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    // "field" is the compiler-generated backing field (C# 14).
    public int Page
    {
        get;
        init => field = Math.Max(1, value);
    } = 1;

    public int PageSize
    {
        get;
        init => field = Math.Clamp(value, 1, MaxPageSize);
    } = DefaultPageSize;

    /// <summary>Optional free-text search; blank means no filter.</summary>
    public string? Search
    {
        get;
        init => field = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    public int Skip => (Page - 1) * PageSize;
}
