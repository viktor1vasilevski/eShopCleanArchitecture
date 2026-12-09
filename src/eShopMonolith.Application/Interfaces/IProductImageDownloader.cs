using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>
/// Downloads a picture from a URL someone else chose (an MCP client, Phase 33). Implemented in Infrastructure with an
/// HTTP client. Everything that keeps such a download safe is the implementation's job: only https and allowed hosts,
/// every redirect checked again, a timeout, and the size limit (<c>ProductImage.MaxSizeInBytes</c>) counted while
/// reading. Whether the bytes are an image is not checked here: that is the same check as for an upload.
/// </summary>
public interface IProductImageDownloader
{
    /// <summary>
    /// The downloaded bytes as a rewindable stream the caller disposes, or a failure
    /// (<c>ProductImage.UrlNotAllowed</c>, <c>ProductImage.DownloadFailed</c>, <c>ProductImage.TooLarge</c>).
    /// Never throws for a bad URL or a failing server.
    /// </summary>
    Task<Result<Stream>> DownloadAsync(string url, CancellationToken cancellationToken = default);
}
