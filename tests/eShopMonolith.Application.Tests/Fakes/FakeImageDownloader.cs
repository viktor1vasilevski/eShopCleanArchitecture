using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Tests.Fakes;

/// <summary>
/// Answers every URL with <see cref="Content"/>, or with <see cref="Failure"/> when one is set. The real downloader
/// (allowlist, redirects, limits) is tested against a fake HTTP handler in the integration tests.
/// </summary>
internal sealed class FakeImageDownloader : IProductImageDownloader
{
    public byte[] Content { get; set; } = [];

    public Error? Failure { get; set; }

    public List<string> Requested { get; } = [];

    public Task<Result<Stream>> DownloadAsync(string url, CancellationToken cancellationToken = default)
    {
        Requested.Add(url);
        return Task.FromResult(Failure is { } error
            ? Result.Failure<Stream>(error)
            : Result.Success<Stream>(new MemoryStream(Content)));
    }
}
