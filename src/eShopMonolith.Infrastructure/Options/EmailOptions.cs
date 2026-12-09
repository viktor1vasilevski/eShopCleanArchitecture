namespace eShopMonolith.Infrastructure.Options;

/// <summary>
/// Bound from <c>Email</c>. With <see cref="Endpoint"/>: Azure Communication Services (managed identity); without it
/// e-mails are only logged (subject only, no address).
/// </summary>
public sealed class EmailOptions
{
    public const string SectionName = "Email";

    /// <summary>The Communication Services endpoint, e.g. https://acs-eshopmonolith.europe.communication.azure.com.</summary>
    public Uri? Endpoint { get; set; }

    /// <summary>The "from" address of the e-mail domain, e.g. DoNotReply@&lt;guid&gt;.azurecomm.net.</summary>
    public string? SenderAddress { get; set; }

    public bool IsConfigured => Endpoint is not null;
}
