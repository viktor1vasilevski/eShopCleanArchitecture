namespace eShopMonolith.Application.Messaging;

/// <summary>Which account e-mail to send. No member uses 0.</summary>
public enum AccountEmailKind
{
    ConfirmEmail = 1,
    ResetPassword = 2,
}
