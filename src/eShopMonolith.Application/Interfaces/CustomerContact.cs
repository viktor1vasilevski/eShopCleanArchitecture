namespace eShopMonolith.Application.Interfaces;

/// <summary>Where to send a customer's e-mails. Personal data: <see cref="ToString"/> leaves it out.</summary>
public sealed record CustomerContact(string Email, string DisplayName)
{
    public override string ToString() => "CustomerContact";
}
