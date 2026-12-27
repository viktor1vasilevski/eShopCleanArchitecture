using System.Diagnostics;
using System.Globalization;
using System.Net.Mime;
using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Infrastructure.Context;
using eShopMonolith.Web.Models;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ViewFeatures;

namespace eShopMonolith.Web.ErrorHandling;

/// <summary>
/// What the visitor sees after <see cref="GlobalExceptionHandler"/> chose the status. Rendered right here, not by sending the
/// request through the pipeline again: the sign-in and the shop's menu read the database, which may be what is broken.
/// </summary>
internal static class ErrorPages
{
    public static Task ShowAsync(HttpContext context)
    {
        var exception = context.Features.GetRequiredFeature<IExceptionHandlerFeature>().Error;
        if (FreeDatabase.IsUsedUp(exception))
            return ShowPausedAsync(context);

        var isDomainRule = exception is DomainException;
        return RenderAsync(context, "Error", new ErrorViewModel
        {
            StatusCode = context.Response.StatusCode,
            Title = isDomainRule ? "This could not be done" : "Something went wrong",
            Message = isDomainRule
                ? exception.Message
                : "An unexpected error occurred while processing your request. Please try again.",
            TraceId = Activity.Current?.TraceId.ToString() ?? context.TraceIdentifier,
        });
    }

    private static Task ShowPausedAsync(HttpContext context)
    {
        var paused = ShopPausedViewModel.At(context.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow());
        context.Response.Headers.RetryAfter = Math.Ceiling(paused.RetryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);

        // The card page and the assistant ask for JSON and show the message themselves.
        return context.Request.Headers.Accept.ToString().Contains(MediaTypeNames.Application.Json, StringComparison.OrdinalIgnoreCase)
            ? context.Response.WriteAsJsonAsync(new { paused.Message })
            : RenderAsync(context, "ShopPaused", paused);
    }

    private static Task RenderAsync<TModel>(HttpContext context, string view, TModel model)
    {
        var metadata = context.RequestServices.GetRequiredService<IModelMetadataProvider>();
        var page = new ViewResult
        {
            ViewName = view,
            ViewData = new ViewDataDictionary<TModel>(metadata, new ModelStateDictionary()) { Model = model },
        };
        return page.ExecuteResultAsync(new ActionContext(context, new RouteData(), new ActionDescriptor()));
    }
}
