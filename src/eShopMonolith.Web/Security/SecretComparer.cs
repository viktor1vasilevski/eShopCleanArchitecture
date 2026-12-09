using System.Security.Cryptography;
using System.Text;

namespace eShopMonolith.Web.Security;

public static class SecretComparer
{
    /// <summary>
    /// Constant time: <c>==</c> stops at the first different character, so timing would leak the matching prefix.
    /// Hashed first, so not even the length leaks.
    /// </summary>
    public static bool Matches(string presented, string expected) =>
        CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(presented)),
            SHA256.HashData(Encoding.UTF8.GetBytes(expected)));
}
