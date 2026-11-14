namespace eShopMonolith.Application.Constants;

/// <summary>
/// How the current session signed in – the standard <c>amr</c> claim (RFC 8176) that ASP.NET Core Identity writes into
/// the sign-in cookie: <c>pwd</c> after a password only, <c>mfa</c> after a password and a second factor. The admin
/// area needs <c>mfa</c> or <see cref="RememberedDevice"/>.
/// </summary>
public static class AuthenticationMethods
{
    public const string ClaimType = "amr";
    public const string Password = "pwd";
    public const string MultiFactor = "mfa";

    /// <summary>
    /// A password on a browser that proved the second factor earlier and was told to remember it (Phase 17). Not a
    /// registered <c>amr</c> value – our own, so a session never claims a code it did not enter.
    /// </summary>
    public const string RememberedDevice = "pwd+remembered-device";
}
