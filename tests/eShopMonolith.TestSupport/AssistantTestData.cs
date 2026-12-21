using System.Net.Http.Json;
using System.Text.RegularExpressions;

namespace eShopMonolith.TestSupport;

public static partial class AssistantTestData
{
    /// <summary>
    /// Sends a message the way the side panel does: JSON, with the anti-forgery token from a page in the header.
    /// <paramref name="withToken"/> <c>false</c> leaves the token out.
    /// </summary>
    public static async Task<HttpResponseMessage> AskAssistantAsync(
        this HttpClient client, string message, IReadOnlyList<object>? history = null, bool withToken = true)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/assistant/messages")
        {
            Content = JsonContent.Create(new { message, history = history ?? [] }),
        };
        if (withToken)
        {
            var page = await client.GetStringAsync("/");
            request.Headers.Add("RequestVerificationToken", AntiForgeryToken().Match(page).Groups[1].Value);
        }

        return await client.SendAsync(request);
    }

    [GeneratedRegex("""name="__RequestVerificationToken"[^>]*value="([^"]+)" """)]
    private static partial Regex AntiForgeryToken();
}
