namespace eShopMonolith.Infrastructure.Options;

/// <summary>Bound from <c>ProductImages</c>: where product pictures may be downloaded from (ADR 0015).</summary>
public sealed class ProductImageDownloadOptions
{
    public const string SectionName = "ProductImages";

    /// <summary>Tests give the client a fake handler under this name.</summary>
    public const string HttpClientName = "ProductImages";

    /// <summary>
    /// Exact names, no wildcards. loremflickr.com redirects to live.staticflickr.com, picsum.photos to
    /// fastly.picsum.photos. Configuration replaces the whole list.
    /// </summary>
    public string[] AllowedHosts { get; set; } =
        ["loremflickr.com", "live.staticflickr.com", "picsum.photos", "fastly.picsum.photos"];

    /// <summary>For the whole download, all redirects included.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>Redirects followed before giving up. loremflickr needs one or two.</summary>
    public int MaxRedirects { get; set; } = 5;
}
