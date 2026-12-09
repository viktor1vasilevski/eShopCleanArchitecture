using System.Text.Json;
using System.Text.Json.Serialization;

namespace eShopMonolith.Application.Messaging;

/// <summary>
/// <b>Only the kind and the user id.</b> The token is a key to the account, so it is made when the e-mail is sent and
/// never stored: a message kept for weeks holds nothing worth stealing and no personal data.
/// </summary>
public sealed record AccountEmailMessage(AccountEmailKind Kind, string UserId)
{
    /// <summary>The type is <c>AccountEmail.&lt;Kind&gt;</c>, so "is one of this kind waiting?" is a column filter.</summary>
    public const string TypePrefix = "AccountEmail.";

    /// <summary>
    /// Per customer and kind. The rate limit is per IP; without this, many IPs could fill a stranger's inbox.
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
