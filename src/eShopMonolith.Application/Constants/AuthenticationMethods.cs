namespace eShopMonolith.Application.Constants;

/// <summary>
/// The <c>amr</c> claim (RFC 8176) in the sign-in cookie: <c>pwd</c> or <c>mfa</c>. The admin area needs <c>mfa</c>
/// or <see cref="RememberedDevice"/>.
/// </summary>
public static class AuthenticationMethods
{
    public const string ClaimType = "amr";
    public const string Password = "pwd";
    public const string MultiFactor = "mfa";

    /// <summary>
    /// A password on a browser that remembers an earlier second factor. Our own value, so a session never claims a
    /// code it did not enter.
    /// </summary>
    public const string RememberedDevice = "pwd+remembered-device";
}
