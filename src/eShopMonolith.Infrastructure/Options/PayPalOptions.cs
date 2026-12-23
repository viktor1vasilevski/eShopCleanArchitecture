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

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret);

    /// <summary>One key without the other is a mistake, not "switched off".</summary>
    internal bool IsComplete => IsConfigured || (string.IsNullOrWhiteSpace(ClientId) && string.IsNullOrWhiteSpace(ClientSecret));
}
