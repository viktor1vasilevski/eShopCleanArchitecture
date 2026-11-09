namespace eShopMonolith.Application.Requests.Account;

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword, string ConfirmNewPassword);
