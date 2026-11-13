namespace eShopMonolith.Application.Requests.Account;

/// <summary>The user id and token from the link in the reset e-mail, and the new password.</summary>
public sealed record ResetPasswordRequest(string UserId, string Token, string NewPassword, string ConfirmNewPassword);
