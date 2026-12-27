using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace eShopMonolith.E2ETests;

/// <summary>
/// A stand-in for PayPal's JavaScript SDK v6, served by <see cref="BankPage"/>. As in the real one, the fields are frames of
/// the bank's site and its script calls the bank itself, so the CSP must allow a script, a frame and a connection.
/// </summary>
internal static class CardFieldsSdk
{
    public const string GoodCard = "4000000000000001";
    public const string DeclinedCard = "4000000000000002";
    public const string UnconfirmedCard = "4000000000000003";

    /// <summary>Its check digit is wrong: the SDK refuses it before it asks anybody.</summary>
    public const string MistypedCard = "4000000000000009";

    private const string Script = """
        (() => {
            const bank = new URL(document.currentScript.src).origin;
            const values = {};
            addEventListener('message', event => {
                if (event.origin === bank) { values[event.data.type] = event.data.value; }
            });
            const field = ({ type }) => {
                const frame = document.createElement('iframe');
                frame.src = `${bank}/field/${type}`;
                frame.title = `${type} field`;
                return frame;
            };
            const submit = async reference => {
                if (!values.number || values.number.endsWith('9')) {
                    throw new Error('CardFields form submit failed: "Invalid card data: card number field is empty or invalid"');
                }
                const response = await fetch(`${bank}/card/${reference}`, { method: 'POST', body: values.number });
                const isConfirmed = await response.json();
                return { state: isConfirmed ? 'succeeded' : 'failed', data: { orderId: reference } };
            };
            window.paypal = {
                createInstance: async ({ clientId, components }) => {
                    if (clientId !== 'public-client-id' || !components.includes('card-fields')) { throw new Error('Wrong shop.'); }
                    return {
                        findEligibleMethods: async () => ({ isEligible: method => method === 'advanced_cards' }),
                        createCardFieldsOneTimePaymentSession: () => ({ createCardFieldsComponent: field, submit }),
                    };
                },
            };
        })();
        """;

    private const string FieldScript = """
        const input = document.querySelector('input');
        input.addEventListener('input', () => parent.postMessage({ type: input.name, value: input.value }, '*'));
        """;

    public static void Map(WebApplication app, FakePaymentGateway bank)
    {
        app.MapGet("/sdk.js", () => Results.Content(Script, "text/javascript"));
        app.MapGet("/field.js", () => Results.Content(FieldScript, "text/javascript"));
        app.MapGet("/field/{type}", (string type) => Results.Content(
            $"""<!DOCTYPE html><html lang="en"><head><title>Field</title></head><body><input name="{type}" aria-label="{type}"><script src="/field.js"></script></body></html>""",
            "text/html"));
        app.MapPost("/card/{reference}", async (string reference, HttpContext context) =>
        {
            context.Response.Headers.AccessControlAllowOrigin = context.Request.Headers.Origin;
            using var reader = new StreamReader(context.Request.Body);
            var number = await reader.ReadToEndAsync();
            if (number == UnconfirmedCard || bank.FindPurchase(reference) is not { } purchase)
                return Results.Json(false);

            if (number == DeclinedCard)
                purchase.CaptureResult = Application.Responses.Payment.ProviderPaymentStatus.Declined;
            purchase.Approve();
            return Results.Json(true);
        });
    }
}