namespace eShopMonolith.Web.Models.Payments;

/// <summary>What the card page's script gets; exactly one of the three.</summary>
/// <param name="Reference">The purchase to pay, for the provider's script.</param>
/// <param name="Next">The page to go to: there is nothing more to do here.</param>
/// <param name="Message">Why it did not work; the customer can try again.</param>
public sealed record CardPaymentAnswerModel(string? Reference = null, string? Next = null, string? Message = null);