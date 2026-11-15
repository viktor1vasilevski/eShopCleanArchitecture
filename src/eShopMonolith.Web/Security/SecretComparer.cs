using System.Security.Cryptography;
using System.Text;

namespace eShopMonolith.Web.Security;

/// <summary>Compares a presented secret (an API key, the readiness key) with the configured one.</summary>
public static class SecretComparer
{
    /// <summary>
    /// Constant-time comparison. A plain <c>==</c> stops at the first different character, so the response time would
    /// tell an attacker how many leading characters are right. Both values are hashed first: the hashes have the same
    /// length whatever was sent, so not even the secret's length leaks, and <c>FixedTimeEquals</c> always looks at
    /// every byte.
    /// </summary>
    public static bool Matches(string presented, string expected) =>
        CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(presented)),
            SHA256.HashData(Encoding.UTF8.GetBytes(expected)));
}
