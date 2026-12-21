using System.Security.Cryptography;
using System.Text;

namespace eShopMonolith.AiQualityTests;

/// <summary>The same id for the same name in every run, so a printed answer can be read back.</summary>
internal static class QualityIds
{
    public static Guid For(string name) => new(SHA256.HashData(Encoding.UTF8.GetBytes(name)).AsSpan(0, 16));
}
