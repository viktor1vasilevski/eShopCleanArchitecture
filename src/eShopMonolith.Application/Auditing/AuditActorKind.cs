namespace eShopMonolith.Application.Auditing;

/// <summary>Who made a change, by role. No member uses 0.</summary>
public enum AuditActorKind
{
    Admin = 1,
    Customer = 2,

    /// <summary>A visitor who is not signed in, e.g. registering or resetting a forgotten password.</summary>
    Anonymous = 3,

    /// <summary>The app itself, outside any request (background work, start-up, test set-up).</summary>
    System = 4,
}
