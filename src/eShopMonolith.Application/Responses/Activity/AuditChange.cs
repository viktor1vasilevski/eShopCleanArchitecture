namespace eShopMonolith.Application.Responses.Activity;

/// <summary>
/// One changed property. <see cref="From"/> and <see cref="To"/> are <c>null</c> for properties whose values are not
/// recorded (names, addresses, texts – personal data or just not worth a copy).
/// </summary>
public sealed record AuditChange(string Property, string? From = null, string? To = null)
{
    public bool HasValues => From is not null || To is not null;
}
