using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using eShopMonolith.Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace eShopMonolith.Infrastructure.Payments;

/// <summary>The access token (OAuth client credentials), kept in memory until shortly before it runs out.</summary>
internal sealed partial class PayPalAccessTokens(
    IHttpClientFactory clients, IOptions<PayPalOptions> options, TimeProvider timeProvider, ILogger<PayPalAccessTokens> logger) : IDisposable
{
    /// <summary>A token must not run out on its way to PayPal.</summary>
    private static readonly TimeSpan Margin = TimeSpan.FromMinutes(1);

    private readonly SemaphoreSlim _oneAtATime = new(1, 1);
    private (string Value, DateTimeOffset GoodUntil)? _current;

    /// <param name="refused">A token PayPal did not accept although its time is not over: get another one.</param>
    /// <exception cref="HttpRequestException">PayPal gave no token.</exception>
    public async Task<string> GetAsync(string? refused, CancellationToken cancellationToken)
    {
        await _oneAtATime.WaitAsync(cancellationToken);
        try
        {
            if (_current is { } known && known.Value != refused && timeProvider.GetUtcNow() < known.GoodUntil)
                return known.Value;

            var token = await RequestAsync(cancellationToken);
            _current = (token.AccessToken!, timeProvider.GetUtcNow() + TimeSpan.FromSeconds(token.ExpiresIn) - Margin);
            return token.AccessToken!;
        }
        finally
        {
            _oneAtATime.Release();
        }
    }

    private async Task<PayPalToken> RequestAsync(CancellationToken cancellationToken)
    {
        var keys = options.Value;
        using var request = new HttpRequestMessage(HttpMethod.Post, "v1/oauth2/token")
        {
            Content = new FormUrlEncodedContent([new("grant_type", "client_credentials")]),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{keys.ClientId}:{keys.ClientSecret}")));

        using var client = clients.CreateClient(PayPalOptions.HttpClientName);
        using var response = await client.SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
            LogKeysRefused(PayPalOptions.SectionName);

        response.EnsureSuccessStatusCode();
        var token = await response.Content.ReadFromJsonAsync<PayPalToken>(PayPalJson.Options, cancellationToken);
        return token?.AccessToken is null ? throw new HttpRequestException("PayPal's answer contains no access token.") : token;
    }

    public void Dispose() => _oneAtATime.Dispose();

    [LoggerMessage(Level = LogLevel.Error, Message = "PayPal refused the shop's keys: check the configuration section {Section}. Nobody can pay online until then.")]
    private partial void LogKeysRefused(string section);
}
