using System.Globalization;
using eShopMonolith.Application.Auditing;
using eShopMonolith.Application.Responses.Activity;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Web.Models.Shared;

namespace eShopMonolith.Web.Areas.Admin.Models.Activity;

public sealed class ActivityIndexViewModel
{
    /// <summary>The entity types that can be filtered by (the audited ones).</summary>
    public static readonly string[] EntityTypes = ["Category", "Customer", "Discount", "Order", "OrderLine", "Payment", "Product", "Review", "User"];

    public required PagedResult<ActivityEntryResponse> Entries { get; init; }

    public string? EntityType { get; init; }
    public Guid? EntityId { get; init; }

    /// <summary>The actor's user id, when the page shows one person's changes (from the customer page).</summary>
    public string? Actor { get; init; }

    public AuditChannel? Channel { get; init; }
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }

    public bool IsFiltered => EntityType is not null || EntityId is not null || Actor is not null || Channel is not null || From is not null || To is not null;

    public PagerViewModel Pager => new()
    {
        Page = Entries.Page,
        TotalPages = Entries.TotalPages,
        TotalCount = Entries.TotalCount,
        RouteValues = new Dictionary<string, string?>
        {
            ["entityType"] = EntityType,
            ["entityId"] = EntityId?.ToString(),
            ["actor"] = Actor,
            ["channel"] = Channel?.ToString(),
            ["from"] = From?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["to"] = To?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        },
    };

    /// <summary>The admin page of an entry's entity, if it has one (action, id); <c>null</c> otherwise.</summary>
    public static (string Controller, string Action)? PageOf(string entityType) => entityType switch
    {
        "Product" => ("Products", "Edit"),
        "Category" => ("Categories", "Edit"),
        "Discount" => ("Discounts", "Edit"),
        "Order" => ("Orders", "Details"),
        _ => null,
    };

    public static string Describe(AuditAction action) => action switch
    {
        AuditAction.Added => "Added",
        AuditAction.Modified => "Changed",
        AuditAction.Deleted => "Deleted",
        AuditAction.CustomerBlocked => "Blocked",
        AuditAction.CustomerUnblocked => "Unblocked",
        AuditAction.AccountDeleted => "Account deleted",
        AuditAction.PasswordReset => "Password reset",
        AuditAction.TwoFactorEnabled => "Two-factor sign-in turned on",
        AuditAction.TwoFactorReset => "Authenticator reset",
        AuditAction.RecoveryCodesRenewed => "New recovery codes",
        AuditAction.TwoFactorDeviceRemembered => "Device remembered for two-factor sign-in",
        AuditAction.TwoFactorDevicesForgotten => "Remembered devices forgotten",
        AuditAction.McpAppConnected => "App connected to the MCP endpoint",
        AuditAction.McpAppRevoked => "App disconnected from the MCP endpoint",
        _ => action.ToString(),
    };

    public static string Describe(AuditChannel channel) => channel switch
    {
        AuditChannel.Web => "Browser",
        AuditChannel.Mcp => "Claude (MCP)",
        AuditChannel.Background => "Background",
        _ => channel.ToString(),
    };
}
