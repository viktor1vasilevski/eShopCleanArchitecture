using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Order;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Web.Areas.Admin.Models.Customers;
using Microsoft.AspNetCore.Mvc;

namespace eShopMonolith.Web.Areas.Admin.Controllers;

/// <summary>Who the customers are, what they ordered and reviewed; blocking accounts that misbehave.</summary>
public sealed class CustomersController(ICustomerAdminService customerService) : AdminControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index(string? search, int page = 1, CancellationToken cancellationToken = default)
    {
        var request = new CustomerListRequest { Search = search, Page = page };
        var customers = await customerService.GetPagedAsync(request, cancellationToken);
        return View(new CustomerIndexViewModel { Customers = customers, Search = request.Search });
    }

    [HttpGet]
    public async Task<IActionResult> Details(string id, CancellationToken cancellationToken)
    {
        var result = await customerService.GetAsync(id, cancellationToken);
        return result.IsFailure ? NotFound() : View(result.Value);
    }

    [HttpPost]
    public async Task<IActionResult> Block(string id, CancellationToken cancellationToken) =>
        Done(id, await customerService.BlockAsync(id, cancellationToken), "The customer is blocked and can no longer log in.");

    [HttpPost]
    public async Task<IActionResult> Unblock(string id, CancellationToken cancellationToken) =>
        Done(id, await customerService.UnblockAsync(id, cancellationToken), "The customer can log in again.");

    private IActionResult Done(string id, Result result, string successMessage)
    {
        if (result.Error == CustomerErrors.NotFound)
            return NotFound();

        if (result.IsSuccess)
            SetStatusMessage(successMessage);
        else
            SetErrorMessage(result.Error.Message);

        return RedirectToAction(nameof(Details), new { id });
    }
}
