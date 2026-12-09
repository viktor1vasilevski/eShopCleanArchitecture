using System.Net;
using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.ValueObjects;
using eShopMonolith.Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace eShopMonolith.Infrastructure.Storage;

/// <summary>
/// Downloads a product picture from a URL an MCP client chose (Phase 33, ADR 0015). The server fetching a URL someone
/// else wrote is the classic SSRF door, so every rule here closes one part of it:
/// <list type="bullet">
///   <item>https on the default port only, and only hosts from <see cref="ProductImageDownloadOptions.AllowedHosts"/>;</item>
///   <item>redirects are not followed by the handler (<c>AllowAutoRedirect = false</c>) but here, and every hop is
///   checked like the first URL – an automatic redirect would leave the list after one step;</item>
///   <item>one timeout for the whole download;</item>
///   <item>the size limit is counted while reading, so a missing or lying <c>Content-Length</c> cannot get past it.</item>
/// </list>
/// Whether the bytes are an image is the upload's check (<c>ImageFormatDetector</c>), the same as for the admin form.
/// </summary>
internal sealed partial class HttpProductImageDownloader(
    HttpClient http,
    IOptions<ProductImageDownloadOptions> options,
    ILogger<HttpProductImageDownloader> logger) : IProductImageDownloader
{
    private const int ChunkSize = 81920;

    public async Task<Result<Stream>> DownloadAsync(string url, CancellationToken cancellationToken = default)
    {
        var settings = options.Value;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var current))
            return Result.Failure<Stream>(CatalogErrors.ImageUrlNotAllowed("The image URL must be an absolute https URL."));

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(settings.Timeout);

        try
        {
            for (var redirects = 0; ; redirects++)
            {
                var refusal = Refusal(current, settings, isRedirect: redirects > 0);
                if (refusal is not null)
                {
                    LogRefused(current.Host, redirects);
                    return Result.Failure<Stream>(CatalogErrors.ImageUrlNotAllowed(refusal));
                }

                using var request = new HttpRequestMessage(HttpMethod.Get, current);
                request.Headers.Accept.ParseAdd("image/jpeg, image/png, image/webp");
                using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);

                if (IsRedirect(response.StatusCode))
                {
                    if (redirects == settings.MaxRedirects)
                        return Failed($"The image URL redirected more than {settings.MaxRedirects} times.");

                    if (response.Headers.Location is not { } location)
                        return Failed("The image server sent a redirect without a target.");

                    // A relative Location is relative to the URL that sent it.
                    current = location.IsAbsoluteUri ? location : new Uri(current, location);
                    continue;
                }

                if (!response.IsSuccessStatusCode)
                    return Failed($"The image server answered {(int)response.StatusCode} {response.ReasonPhrase}.");

                // Only a shortcut: a server may send no Content-Length, or a wrong one. The counter below decides.
                if (response.Content.Headers.ContentLength > ProductImage.MaxSizeInBytes)
                    return Result.Failure<Stream>(CatalogErrors.ImageTooLarge);

                await using var body = await response.Content.ReadAsStreamAsync(timeout.Token);
                var content = await ReadLimitedAsync(body, timeout.Token);
                if (content is null)
                    return Result.Failure<Stream>(CatalogErrors.ImageTooLarge);

                LogDownloaded(current.Host, content.Length, redirects);
                return Result.Success<Stream>(content);
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Failed($"The image server did not answer within {settings.Timeout.TotalSeconds:0} seconds.");
        }
        catch (HttpRequestException ex)
        {
            LogUnreachable(ex, current.Host);
            return Failed("The image server could not be reached.");
        }
    }

    /// <summary>Why <paramref name="url"/> may not be fetched, or <c>null</c> if it may.</summary>
    private static string? Refusal(Uri url, ProductImageDownloadOptions settings, bool isRedirect)
    {
        var what = isRedirect ? $"The image URL redirected to {url.Scheme}://{url.Host}, which" : $"{url.Scheme}://{url.Host}";
        if (url.Scheme != Uri.UriSchemeHttps || !url.IsDefaultPort)
            return isRedirect ? $"{what} is not https on the default port." : "Only https URLs on the default port are allowed.";

        if (!string.IsNullOrEmpty(url.UserInfo))
            return "A URL with a user name or password is not allowed.";

        // Exact names: "ends with" would let loremflickr.com.evil.example through.
        if (!settings.AllowedHosts.Contains(url.IdnHost, StringComparer.OrdinalIgnoreCase))
            return isRedirect
                ? $"{what} is not an allowed image host."
                : $"{url.Host} is not an allowed image host. Allowed: {string.Join(", ", settings.AllowedHosts)}.";

        return null;
    }

    private static bool IsRedirect(HttpStatusCode status) => status is HttpStatusCode.MovedPermanently or HttpStatusCode.Found
        or HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect;

    /// <summary>The body in memory, or <c>null</c> as soon as it passes the limit (one byte more is enough to know).</summary>
    private static async Task<MemoryStream?> ReadLimitedAsync(Stream body, CancellationToken cancellationToken)
    {
        var content = new MemoryStream();
        var chunk = new byte[ChunkSize];
        int read;
        while ((read = await body.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (content.Length + read > ProductImage.MaxSizeInBytes)
            {
                await content.DisposeAsync();
                return null;
            }

            content.Write(chunk, 0, read);
        }

        content.Position = 0;
        return content;
    }

    private static Result<Stream> Failed(string reason) => Result.Failure<Stream>(CatalogErrors.ImageDownloadFailed(reason));

    [LoggerMessage(Level = LogLevel.Warning, Message = "Product image download refused: host {Host} (after {Redirects} redirects) is not allowed.")]
    private partial void LogRefused(string host, int redirects);

    [LoggerMessage(Level = LogLevel.Information, Message = "Product image downloaded from {Host}: {Length} bytes after {Redirects} redirects.")]
    private partial void LogDownloaded(string host, long length, int redirects);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Product image server {Host} could not be reached.")]
    private partial void LogUnreachable(Exception exception, string host);
}
