using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Domain.Helpers;
using eShopMonolith.Domain.Primitives;

namespace eShopMonolith.Domain.ValueObjects;

/// <summary>Where an order is delivered. Personal data: only the customer and the admin see it.</summary>
public sealed class DeliveryAddress : ValueObject
{
    public const int FullNameMaxLength = 100;
    public const int StreetMaxLength = 200;
    public const int CityMaxLength = 100;
    public const int PostalCodeMaxLength = 20;
    public const int CountryMaxLength = 100;
    public const int PhoneMaxLength = 30;

    public string FullName { get; }
    public string Street { get; }
    public string City { get; }
    public string PostalCode { get; }
    public string Country { get; }
    public string Phone { get; }

    // Also used by EF Core when loading from the database (binds parameters to properties by name).
    private DeliveryAddress(string fullName, string street, string city, string postalCode, string country, string phone)
    {
        FullName = fullName;
        Street = street;
        City = city;
        PostalCode = postalCode;
        Country = country;
        Phone = phone;
    }

    public static DeliveryAddress Create(string? fullName, string? street, string? city, string? postalCode, string? country, string? phone) =>
        new(
            Required(fullName, FullNameMaxLength, "Full name"),
            Required(street, StreetMaxLength, "Street"),
            Required(city, CityMaxLength, "City"),
            Required(postalCode, PostalCodeMaxLength, "Postal code"),
            Required(country, CountryMaxLength, "Country"),
            Required(phone, PhoneMaxLength, "Phone"));

    /// <summary>
    /// Replaces the address of an order whose customer deleted their account. A new instance every time:
    /// EF Core tracks an owned value per owner, so orders must not share one.
    /// </summary>
    public static DeliveryAddress Anonymised() => new("Deleted customer", "-", "-", "-", "-", "-");

    private static string Required(string? value, int maxLength, string field) =>
        DomainGuard.RequiredText(value, maxLength, DomainErrorCodes.AddressFieldRequired, DomainErrorCodes.AddressFieldTooLong, field);

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return FullName;
        yield return Street;
        yield return City;
        yield return PostalCode;
        yield return Country;
        yield return Phone;
    }
}
