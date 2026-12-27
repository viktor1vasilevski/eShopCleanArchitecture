using System.ComponentModel.DataAnnotations;
using eShopMonolith.Application.Responses.Order;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Domain.ValueObjects;

namespace eShopMonolith.Web.Models.Orders;

/// <summary>Checkout form. DataAnnotations are for browser-side UX only; <c>CheckoutRequestValidator</c> decides.</summary>
public sealed class CheckoutViewModel
{
    [Required(ErrorMessage = "Full name is required.")]
    [StringLength(DeliveryAddress.FullNameMaxLength)]
    [Display(Name = "Full name")]
    public string? FullName { get; set; }

    [Required(ErrorMessage = "Street is required.")]
    [StringLength(DeliveryAddress.StreetMaxLength)]
    [Display(Name = "Street and number")]
    public string? Street { get; set; }

    [Required(ErrorMessage = "City is required.")]
    [StringLength(DeliveryAddress.CityMaxLength)]
    public string? City { get; set; }

    [Required(ErrorMessage = "Postal code is required.")]
    [StringLength(DeliveryAddress.PostalCodeMaxLength)]
    [Display(Name = "Postal code")]
    public string? PostalCode { get; set; }

    [Required(ErrorMessage = "Country is required.")]
    [StringLength(DeliveryAddress.CountryMaxLength)]
    public string? Country { get; set; }

    [Required(ErrorMessage = "Phone is required.")]
    [StringLength(DeliveryAddress.PhoneMaxLength)]
    [Phone(ErrorMessage = "Enter a phone number the courier can call.")]
    public string? Phone { get; set; }

    public PaymentMethod PaymentMethod { get; set; } = PaymentMethod.OnDelivery;

    /// <summary>Only for <see cref="PaymentMethod.Online"/>.</summary>
    public PaymentChannel PaymentChannel { get; set; } = PaymentChannel.ProviderPage;

    /// <summary>E.g. "PayPal"; <c>null</c> = only payment on delivery is offered.</summary>
    public string? OnlineProvider { get; set; }

    /// <summary>Whether the customer confirmed the e-mail address; without it the page shows how to (an order needs it).</summary>
    public bool EmailConfirmed { get; set; }

    /// <summary>Read-only summary; not posted back (the server always uses the stored basket).</summary>
    public BasketResponse Basket { get; set; } = BasketResponse.Empty;
}
