using System.Text.Json;
using System.Text.Json.Serialization;

namespace eShopMonolith.Application.Messaging;

/// <summary>
/// The payload of an account e-mail (confirm the address, reset the password) in the outbox: <b>only the kind and the
/// user id</b>. The link's token is a secret – a key to the account – so it is never stored: the processor asks
/// Identity for a fresh one when it sends (<c>IAccountEmailContent</c>), and reads the address then too. A message kept
/// for weeks (sent, or given up) therefore holds nothing worth stealing and no personal data.
/// </summary>
public sealed record AccountEmailMessage(AccountEmailKind Kind, string UserId)
{
    /// <summary>The outbox type is <c>AccountEmail.&lt;Kind&gt;</c>, so "is one of this kind waiting?" is a plain column filter.</summary>
    public const string TypePrefix = "AccountEmail.";

    /// <summary>
    /// The shortest time between two account e-mails of the same kind to one customer. The rate limit is per IP; without
    /// this, somebody with many addresses could fill a stranger's inbox with "reset your password".
    /// </summary>
    public static readonly TimeSpan MinInterval = TimeSpan.FromMinutes(2);

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public static string TypeFor(AccountEmailKind kind) => TypePrefix + kind;

    public string Serialize() => JsonSerializer.Serialize(this, JsonOptions);

    /// <summary>Reads a payload; throws <see cref="JsonException"/> if it is not one.</summary>
    public static AccountEmailMessage Deserialize(string payload) =>
        JsonSerializer.Deserialize<AccountEmailMessage>(payload, JsonOptions)
        ?? throw new JsonException("The payload is empty.");

    public override string ToString() => Kind.ToString();
}
