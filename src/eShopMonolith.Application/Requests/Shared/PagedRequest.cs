namespace eShopMonolith.Application.Requests.Shared;

/// <summary>Page number and size for a list. Out-of-range values are clamped instead of rejected.</summary>
public record PagedRequest
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    /// <summary>
    /// Far more pages than any list here has, but small enough that <see cref="Skip"/> (at most
    /// 100,000 × <see cref="MaxPageSize"/> = 10 million) can never overflow. Without it <c>?page=2147483647</c> made
    /// <c>Skip</c> negative and SQL Server refused the query (500).
    /// </summary>
    public const int MaxPage = 100_000;

    // "field" is the compiler-generated backing field (C# 14).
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

    /// <summary>Optional free-text search; blank means no filter.</summary>
    public string? Search
    {
        get;
        init => field = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    public int Skip => (Page - 1) * PageSize;
}
