namespace eShopMonolith.Web.Areas.Admin.Controllers;

/// <summary>
/// The one admin page that a session without a second factor may open: the page that sets the second factor up
/// (<see cref="AdminControllerBase.OnActionExecutionAsync"/>).
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class AllowWithoutSecondFactorAttribute : Attribute;
