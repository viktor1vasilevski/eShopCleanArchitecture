namespace eShopMonolith.Infrastructure.Options;

/// <summary>Bound from <c>Outbox</c>.</summary>
public sealed class OutboxOptions
{
    public const string SectionName = "Outbox";

    /// <summary>How long the background service waits between two rounds when there is nothing to send.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(5);
}

/// <summary>
/// Bound from <c>Email</c>. With <see cref="Endpoint"/> set (Azure, Phase 8) e-mails go through Azure Communication
/// Services with the app's managed identity; without it they are only logged (subject only, no address).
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
