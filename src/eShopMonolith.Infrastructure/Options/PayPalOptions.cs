namespace eShopMonolith.Infrastructure.Options;

/// <summary>
/// Bound from <c>PayPalUs</c>: the keys of the sandbox seller (a US business account – PayPal stopped the payments of a
/// seller from North Macedonia). Without them online payment is not offered. Locally from User Secrets, never from a file
/// in the repository.
/// </summary>
public sealed class PayPalOptions
{
    public const string SectionName = "PayPalUs";

    /// <summary>Tests give the client a fake handler under this name.</summary>
    public const string HttpClientName = "PayPal";

    public string? ClientId { get; set; }

    public string? ClientSecret { get; set; }

    /// <summary>
    /// The id PayPal gave to the address it sends its messages to. Not a secret. Without it the shop only asks PayPal and is
    /// not told: so on a developer's computer, which PayPal cannot reach.
    /// </summary>
    public string? WebhookId { get; set; }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret);

    public bool HasWebhook => IsConfigured && !string.IsNullOrWhiteSpace(WebhookId);

    /// <summary>One key without the other is a mistake, not "switched off"; so is a webhook without the keys.</summary>
    internal bool IsComplete => IsConfigured
        || (string.IsNullOrWhiteSpace(ClientId) && string.IsNullOrWhiteSpace(ClientSecret) && string.IsNullOrWhiteSpace(WebhookId));
}
