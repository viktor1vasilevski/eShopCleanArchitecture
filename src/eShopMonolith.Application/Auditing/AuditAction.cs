namespace eShopMonolith.Application.Auditing;

/// <summary>What happened. 1–3 come from the change tracker; from 10 on they are security events written by code.</summary>
public enum AuditAction
{
    Added = 1,
    Modified = 2,
    Deleted = 3,

    CustomerBlocked = 10,
    CustomerUnblocked = 11,
    AccountDeleted = 12,
    PasswordReset = 13,

    TwoFactorEnabled = 14,
    TwoFactorReset = 15,
    RecoveryCodesRenewed = 16,
    TwoFactorDeviceRemembered = 17,
    TwoFactorDevicesForgotten = 18,

    // Phase 22: apps connected to the MCP endpoint over OAuth.
    McpAppConnected = 19,
    McpAppRevoked = 20,
}
