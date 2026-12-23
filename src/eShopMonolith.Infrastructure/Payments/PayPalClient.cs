using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Infrastructure.Options;
using Microsoft.Extensions.Logging;

namespace eShopMonolith.Infrastructure.Payments;

/// <summary>One signed-in request to PayPal, and whether there was an answer at all.</summary>
internal sealed partial class PayPalClient(IHttpClientFactory clients, PayPalAccessTokens tokens, ILogger<PayPalClient> logger)
{
    /// <summary>Succeeds with whatever PayPal says about this request; fails when it says nothing.</summary>
    public async Task<Result<PayPalAnswer<T>>> SendAsync<T>(
        HttpMethod method, string path, string? requestId, object? body, CancellationToken cancellationToken)
        where T : class
    {
        var operation = $"{method} {path}";
        try
        {
            using var client = clients.CreateClient(PayPalOptions.HttpClientName);
            var token = await tokens.GetAsync(refused: null, cancellationToken);
            var response = await SendOnceAsync(client, method, path, requestId, body, token, cancellationToken);
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                response.Dispose();
                token = await tokens.GetAsync(refused: token, cancellationToken);
                response = await SendOnceAsync(client, method, path, requestId, body, token, cancellationToken);
            }

            using (response)
            {
                if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500)
                {
                    LogUnavailable(null, operation, (int)response.StatusCode);
                    return Result.Failure<PayPalAnswer<T>>(PaymentErrors.ProviderUnavailable);
                }

                return Result.Success(response.IsSuccessStatusCode
                    ? new PayPalAnswer<T>(response.StatusCode, await ReadJsonAsync<T>(response, cancellationToken), null)
                    : new PayPalAnswer<T>(response.StatusCode, null, await ReadJsonAsync<PayPalProblem>(response, cancellationToken)));
            }
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            LogUnavailable(ex, operation, null);
            return Result.Failure<PayPalAnswer<T>>(PaymentErrors.ProviderUnavailable);
        }
        catch (HttpRequestException ex)
        {
            LogUnavailable(ex, operation, (int?)ex.StatusCode);
            return Result.Failure<PayPalAnswer<T>>(PaymentErrors.ProviderUnavailable);
        }
    }

    private static async Task<HttpResponseMessage> SendOnceAsync(
        HttpClient client, HttpMethod method, string path, string? requestId, object? body, string token, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (requestId is not null)
            request.Headers.Add("PayPal-Request-Id", requestId);
        if (body is not null)
            request.Content = JsonContent.Create(body, options: PayPalJson.Options);

        return await client.SendAsync(request, cancellationToken);
    }

    /// <summary><c>null</c> if it is not JSON, e.g. a maintenance page: the callers treat that as a useless answer.</summary>
    private static async Task<T?> ReadJsonAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
        where T : class
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<T>(PayPalJson.Options, cancellationToken);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "PayPal did not answer {Operation} (status {Status}).")]
    private partial void LogUnavailable(Exception? exception, string operation, int? status);
}

/// <param name="Body">After a success; <c>null</c> if it was not JSON.</param>
/// <param name="Problem">After a refusal.</param>
internal sealed record PayPalAnswer<T>(HttpStatusCode Status, T? Body, PayPalProblem? Problem);
