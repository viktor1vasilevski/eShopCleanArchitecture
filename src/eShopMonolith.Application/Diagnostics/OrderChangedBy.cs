namespace eShopMonolith.Application.Diagnostics;

/// <summary>Values of the <c>changed_by</c> tag of <c>shop.orders.status_changes</c> (<see cref="ShopMetrics"/>).</summary>
public static class OrderChangedBy
{
    public const string Customer = "customer";
    public const string Admin = "admin";

    /// <summary>The background work, e.g. an order that was not paid in time.</summary>
    public const string System = "system";
}
