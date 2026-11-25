namespace eShopMonolith.Application.Tests.Fakes;

/// <summary>A token is the row version in base64: one that cannot be decoded can never match the stored version.</summary>
internal static class ConcurrencyTokens
{
    public const string Invalid = "not base64!";

    public static bool IsValid(string token)
    {
        try
        {
            Convert.FromBase64String(token);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
