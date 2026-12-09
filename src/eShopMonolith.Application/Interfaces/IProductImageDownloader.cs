using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>
/// Downloads from a URL an MCP client chose. Keeping that safe is the implementation's job (ADR 0015); whether the
/// bytes are an image is checked later, as for an upload.
/// </summary>
public interface IProductImageDownloader
{
    /// <summary>A rewindable stream the caller disposes. Never throws for a bad URL or a failing server.</summary>
    Task<Result<Stream>> DownloadAsync(string url, CancellationToken cancellationToken = default);
}
