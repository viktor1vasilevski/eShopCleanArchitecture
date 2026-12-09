namespace eShopMonolith.Infrastructure.Options;

/// <summary>
/// Bound from <c>ProductImages</c>. Where the server may download product pictures from (Phase 33, the MCP tool
/// <c>SetProductImage</c>). Every host a download touches – the first URL and every redirect – must be in
/// <see cref="AllowedHosts"/>; see ADR 0015.
/// </summary>
public sealed class ProductImageDownloadOptions
{
    public const string SectionName = "ProductImages";

    /// <summary>The name of the downloader's HTTP client (tests give it a fake handler under this name).</summary>
    public const string HttpClientName = "ProductImages";

    /// <summary>
    /// Exact host names (no wildcards, no ports): https on port 443 only. loremflickr.com redirects to
    /// live.staticflickr.com, picsum.photos to fastly.picsum.photos. Set in configuration, the list replaces this one.
    /// </summary>
    public string[] AllowedHosts { get; set; } =
        ["loremflickr.com", "live.staticflickr.com", "picsum.photos", "fastly.picsum.photos"];

    /// <summary>For the whole download, all redirects included.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>Redirects followed before giving up. loremflickr needs one or two.</summary>
    public int MaxRedirects { get; set; } = 5;
}
