using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using eShopMonolith.Application.Requests.Payment;

namespace eShopMonolith.TestSupport;

/// <summary>
/// PayPal's server in memory, speaking the messages of its published specification (Orders v2, Payments v2, Webhooks v1). It signs
/// its callers in, remembers <c>PayPal-Request-Id</c>, and answers with the payer's personal data, as the real one does.
/// </summary>
public sealed class FakePayPal
{
    public const string PayerEmail = "payer@personal.test";

    private readonly ConcurrentDictionary<string, FakePayPalOrder> _orders = new();
    private readonly ConcurrentDictionary<string, string> _orderByRequestId = new();
    private readonly ConcurrentDictionary<string, byte> _tokens = new();
    private readonly ConcurrentQueue<(string PathPart, Func<CancellationToken, Task<HttpResponseMessage>> Answer)> _next = new();

    /// <summary>New for every run, so nothing in the repository looks like a key.</summary>
    public string ClientId { get; } = $"client-{Guid.NewGuid():N}";
    public string ClientSecret { get; } = $"secret-{Guid.NewGuid():N}";
    public string WebhookId { get; } = $"{Guid.NewGuid():N}"[..17].ToUpperInvariant();

    public int TokenLifetimeSeconds { get; set; } = 32_400;

    /// <summary>Everything asked, in order.</summary>
    public ConcurrentQueue<FakePayPalRequest> Requests { get; } = new();

    /// <summary>Every token ever given out.</summary>
    public ConcurrentQueue<string> IssuedTokens { get; } = new();

    public FakePayPalOrder Order(string id) => _orders[id];

    public IEnumerable<FakePayPalRequest> RequestsTo(string pathEnd) => Requests.Where(r => r.Uri.AbsolutePath.EndsWith(pathEnd, StringComparison.Ordinal));

    /// <summary>All tokens stop working before their time.</summary>
    public void RevokeTokens() => _tokens.Clear();

    /// <summary>The next request whose path contains this gets this answer instead.</summary>
    public void AnswerNext(string pathPart, HttpStatusCode status, string body = "") =>
        AnswerNext(pathPart, _ => Task.FromResult(Json(status, body)));

    public void AnswerNext(string pathPart, Func<CancellationToken, Task<HttpResponseMessage>> answer) => _next.Enqueue((pathPart, answer));

    public static string Problem(string name, string issue) =>
        $$"""{"name":"{{name}}","debug_id":"b1d1f06c7246c","message":"The request failed.","details":[{"issue":"{{issue}}","description":"Why."}]}""";

    /// <summary>The message PayPal sends when an order was approved or its money arrived.</summary>
    public PaymentNotification Message(string eventType, FakePayPalOrder order) => Sign(order.MessageJson(eventType));

    /// <summary>Any text, really sent by PayPal.</summary>
    public PaymentNotification Sign(string body)
    {
        var (id, time) = (Guid.NewGuid().ToString(), "2026-12-23T20:00:00Z");
        return new PaymentNotification(new Dictionary<string, string>
        {
            ["Paypal-Transmission-Id"] = id,
            ["Paypal-Transmission-Time"] = time,
            ["Paypal-Transmission-Sig"] = Signature(id, time, WebhookId, body),
            ["Paypal-Cert-Url"] = "https://api.sandbox.paypal.com/v1/notifications/certs/CERT-1",
            ["Paypal-Auth-Algo"] = "SHA256withRSA",
        }, Encoding.UTF8.GetBytes(body));
    }

    public HttpMessageHandler CreateHandler() => new Handler(this);

    private async Task<HttpResponseMessage> AnswerAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri!;
        var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        var requestId = request.Headers.TryGetValues("PayPal-Request-Id", out var ids) ? ids.Single() : null;
        Requests.Enqueue(new FakePayPalRequest(request.Method, uri, requestId, body));

        if (_next.TryPeek(out var next) && uri.AbsolutePath.Contains(next.PathPart, StringComparison.Ordinal) && _next.TryDequeue(out next))
            return await next.Answer(cancellationToken);

        if (uri.AbsolutePath == "/v1/oauth2/token")
            return Token(request, body);
        if (request.Headers.Authorization is not { Scheme: "Bearer", Parameter: { } token } || !_tokens.ContainsKey(token))
            return Json(HttpStatusCode.Unauthorized, """{"error":"invalid_token","error_description":"Token signature verification failed"}""");

        var path = uri.AbsolutePath.Trim('/').Split('/');
        return (request.Method.Method, path) switch
        {
            ("POST", ["v2", "checkout", "orders"]) => Create(requestId!, body),
            ("GET", ["v2", "checkout", "orders", var id]) => WithOrder(id, o => Json(HttpStatusCode.OK, o.ToJson())),
            ("POST", ["v2", "checkout", "orders", var id, "capture"]) => WithOrder(id, Capture),
            ("GET", ["v2", "payments", "captures", var id]) => WithCapture(id, o => Json(HttpStatusCode.OK, o.CaptureJson().ToJsonString())),
            ("POST", ["v2", "payments", "captures", var id, "refund"]) => WithCapture(id, o => Refund(o, body)),
            ("POST", ["v1", "notifications", "verify-webhook-signature"]) => Verify(body),
            _ => Json(HttpStatusCode.NotFound, Problem("RESOURCE_NOT_FOUND", "INVALID_URI")),
        };
    }

    private HttpResponseMessage Token(HttpRequestMessage request, string body)
    {
        var expected = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{ClientId}:{ClientSecret}"));
        if (request.Headers.Authorization is not { Scheme: "Basic", Parameter: { } given } || given != expected || body != "grant_type=client_credentials")
            return Json(HttpStatusCode.Unauthorized, """{"error":"invalid_client","error_description":"Client Authentication failed"}""");

        var token = $"A21-{Guid.NewGuid():N}";
        _tokens[token] = 0;
        IssuedTokens.Enqueue(token);
        return Json(HttpStatusCode.OK, $$"""{"scope":"x","access_token":"{{token}}","token_type":"Bearer","app_id":"APP-1","expires_in":{{TokenLifetimeSeconds}},"nonce":"n"}""");
    }

    private HttpResponseMessage Create(string requestId, string body)
    {
        var request = JsonNode.Parse(body)!;
        var amount = request["purchase_units"]![0]!["amount"]!;
        var isCard = request["payment_source"]?["card"] is not null;
        var id = _orderByRequestId.GetOrAdd(requestId, _ => $"{Guid.NewGuid():N}"[..17].ToUpperInvariant());
        var order = _orders.GetOrAdd(id, _ => new FakePayPalOrder(id, (string)amount["value"]!, (string)amount["currency_code"]!, isCard));
        return Json(HttpStatusCode.OK, order.ToJson());
    }

    private static HttpResponseMessage Capture(FakePayPalOrder order)
    {
        if (order.Status == "COMPLETED")
            return Json(HttpStatusCode.UnprocessableEntity, Problem("UNPROCESSABLE_ENTITY", "ORDER_ALREADY_CAPTURED"));
        // A card is charged whatever 3-D Secure said: PayPal leaves that decision to the shop.
        if (order.Status != "APPROVED" && !order.HasCard)
            return Json(HttpStatusCode.UnprocessableEntity, Problem("UNPROCESSABLE_ENTITY", "ORDER_NOT_APPROVED"));

        order.Captures++;
        order.Status = "COMPLETED";
        var answer = Json(HttpStatusCode.Created, order.ToJson());
        // From now on a purchase with a declined card looks as if it still waits.
        if (order is { IsCard: true, CaptureStatus: "DECLINED" })
            order.Status = "CREATED";
        return answer;
    }

    private static HttpResponseMessage Refund(FakePayPalOrder order, string body)
    {
        order.Refunds.Add(decimal.Parse((string)JsonNode.Parse(body)!["amount"]!["value"]!, CultureInfo.InvariantCulture));
        if (order.RefundStatus == "COMPLETED")
            order.CaptureStatus = "REFUNDED";
        return Json(HttpStatusCode.Created, JsonSerializer.Serialize(new { id = "1JU08902781691411", status = order.RefundStatus }));
    }

    /// <summary>Over the text as it was sent: a message that was read and written again is no longer the same.</summary>
    private HttpResponseMessage Verify(string body)
    {
        using var json = JsonDocument.Parse(body);
        string Text(string name) => json.RootElement.GetProperty(name).GetString()!;
        var expected = Signature(
            Text("transmission_id"), Text("transmission_time"), WebhookId, json.RootElement.GetProperty("webhook_event").GetRawText());
        var isGenuine = Text("webhook_id") == WebhookId && Text("transmission_sig") == expected
            && Text("auth_algo") == "SHA256withRSA" && Text("cert_url").StartsWith("https://api.sandbox.paypal.com/", StringComparison.Ordinal);
        return Json(HttpStatusCode.OK, $$"""{"verification_status":"{{(isGenuine ? "SUCCESS" : "FAILURE")}}"}""");
    }

    private string Signature(string id, string time, string webhookId, string body) => Convert.ToBase64String(
        HMACSHA256.HashData(Encoding.UTF8.GetBytes(ClientSecret), Encoding.UTF8.GetBytes($"{id}|{time}|{webhookId}|{body}")));

    private HttpResponseMessage WithOrder(string id, Func<FakePayPalOrder, HttpResponseMessage> answer) =>
        _orders.TryGetValue(id, out var order) ? answer(order) : Json(HttpStatusCode.NotFound, Problem("RESOURCE_NOT_FOUND", "INVALID_RESOURCE_ID"));

    private HttpResponseMessage WithCapture(string id, Func<FakePayPalOrder, HttpResponseMessage> answer) =>
        WithOrder(_orders.Values.FirstOrDefault(o => o.CaptureId == id)?.Id ?? string.Empty, answer);

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class Handler(FakePayPal payPal) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = await payPal.AnswerAsync(request, cancellationToken);
            response.RequestMessage = request;
            return response;
        }
    }
}

public sealed record FakePayPalRequest(HttpMethod Method, Uri Uri, string? RequestId, string Body);

/// <summary>A purchase at PayPal; the states are PayPal's own words.</summary>
public sealed class FakePayPalOrder(string id, string amount, string currency, bool isCard = false)
{
    public const string CardDigits = "7704";

    private JsonObject? _threeDSecure;

    public string Id { get; } = id;
    public string CaptureId { get; } = $"C{id}";
    public string ApprovalUrl { get; set; } = $"https://www.sandbox.paypal.com/checkoutnow?token={id}";
    public bool IsCard { get; } = isCard;
    public string Status { get; set; } = isCard ? "CREATED" : "PAYER_ACTION_REQUIRED";

    /// <summary>The customer typed a card.</summary>
    public bool HasCard { get; private set; }

    /// <summary>How often PayPal was asked to take the money, and did or was refused by the bank.</summary>
    public int Captures { get; set; }

    public string CaptureStatus { get; set; } = "COMPLETED";
    public string RefundStatus { get; set; } = "COMPLETED";
    public string Amount { get; set; } = amount;
    public List<decimal> Refunds { get; } = [];

    /// <summary>
    /// The customer typed a card, and this is what 3-D Secure found out. The order stays <c>CREATED</c>, as at the real PayPal.
    /// </summary>
    public void TypeCard(string? liabilityShift, string? enrollment, string? authentication)
    {
        HasCard = true;
        _threeDSecure = new JsonObject { ["data_only"] = false };
        if (liabilityShift is not null)
            _threeDSecure["liability_shift"] = liabilityShift;
        if (enrollment is null && authentication is null)
            return;

        var details = new JsonObject();
        if (enrollment is not null)
            details["enrollment_status"] = enrollment;
        if (authentication is not null)
            details["authentication_status"] = authentication;
        _threeDSecure["three_d_secure"] = details;
    }

    internal string ToJson()
    {
        var unit = new JsonObject { ["reference_id"] = "default" };
        if (Status == "COMPLETED" || Captures > 0)
            unit["payments"] = new JsonObject { ["captures"] = new JsonArray(CaptureJson()) };

        var source = new JsonObject();
        if (IsCard)
        {
            var card = new JsonObject { ["last_digits"] = CardDigits, ["brand"] = "VISA" };
            if (_threeDSecure is not null)
                card["authentication_result"] = _threeDSecure.DeepClone();
            source["card"] = card;
        }

        return new JsonObject
        {
            ["id"] = Id,
            ["status"] = Status,
            ["payment_source"] = source,
            ["payer"] = new JsonObject { ["email_address"] = FakePayPal.PayerEmail },
            ["purchase_units"] = new JsonArray(unit),
            ["links"] = new JsonArray(
                new JsonObject { ["href"] = $"https://api-m.sandbox.paypal.com/v2/checkout/orders/{Id}", ["rel"] = "self", ["method"] = "GET" },
                new JsonObject { ["href"] = ApprovalUrl, ["rel"] = "payer-action", ["method"] = "GET" }),
        }.ToJsonString();
    }

    internal string MessageJson(string eventType)
    {
        var isAboutMoney = eventType.StartsWith("PAYMENT.", StringComparison.Ordinal);
        var resource = isAboutMoney ? CaptureJson() : JsonNode.Parse(ToJson())!;
        if (isAboutMoney)
            resource["supplementary_data"] = new JsonObject { ["related_ids"] = new JsonObject { ["order_id"] = Id } };

        return new JsonObject
        {
            ["id"] = "WH-1",
            ["event_type"] = eventType,
            ["resource_type"] = isAboutMoney ? "capture" : "checkout-order",
            ["resource"] = resource,
        }.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    internal JsonObject CaptureJson() => new()
    {
        ["id"] = CaptureId,
        ["status"] = CaptureStatus,
        ["amount"] = new JsonObject { ["currency_code"] = currency, ["value"] = Amount },
    };
}
