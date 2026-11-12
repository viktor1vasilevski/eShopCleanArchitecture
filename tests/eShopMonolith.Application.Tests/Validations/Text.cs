namespace eShopMonolith.Application.Tests.Validations;

/// <summary>Strings of an exact length, for the "at the limit passes, one more fails" tests.</summary>
internal static class Text
{
    public static string OfLength(int length) => new('a', length);
}
