using System.ComponentModel.DataAnnotations;
using eShopMonolith.Application.Responses.Order;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.ValueObjects;
using eShopMonolith.Web.Models.Shared;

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

    /// <summary>Read-only summary; not posted back (the server always uses the stored basket).</summary>
    public BasketResponse Basket { get; set; } = BasketResponse.Empty;
}

public sealed class MyOrdersViewModel
{
    public required PagedResult<OrderSummaryResponse> Orders { get; init; }

    public PagerViewModel Pager => new()
    {
        Page = Orders.Page,
        TotalPages = Orders.TotalPages,
        TotalCount = Orders.TotalCount,
    };
}
