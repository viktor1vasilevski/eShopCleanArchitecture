using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Responses.Shared;
using FluentValidation.Results;
using ModelContextProtocol.Protocol;
using Result = eShopMonolith.Application.Responses.Shared.Result;

namespace eShopMonolith.Web.Mcp;

/// <summary>
/// Maps what a use case returned to what an MCP tool returns – the counterpart of "map the <c>Result</c> to a view
/// or redirect" in the admin controllers.
/// <para>
/// A failure is a <b>tool error</b> (<c>isError: true</c> with a text), not an exception: the text is data for the
/// model, which can correct its input and call again. An exception would only tell it "something went wrong".
/// </para>
/// </summary>
internal static class ToolResults
{
    /// <summary>Key in the result's <c>_meta</c> that carries the error code (also read by the tool call log).</summary>
    public const string ErrorCodeMetaKey = "errorCode";

    public const string ValidationErrorCode = "Validation.Failed";

    /// <summary>camelCase, enums by name ("Placed", not 1): readable for a model and stable if an enum gets a new value.</summary>
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>The use case's response as JSON.</summary>
    public static CallToolResult Ok<T>(T value) => Text(JsonSerializer.Serialize(value, Json));

    /// <summary>A success with nothing to return but a sentence.</summary>
    public static CallToolResult Done(string message) => Text(message);

    /// <summary>FluentValidation errors: one line per problem, with the field name.</summary>
    public static CallToolResult Invalid(ValidationResult validation)
    {
        var text = new StringBuilder("Validation failed. Nothing was changed.");
        foreach (var error in validation.Errors)
            text.Append('\n').Append("- ").Append(error.PropertyName).Append(": ").Append(error.ErrorMessage);

        return Error(ValidationErrorCode, text.ToString());
    }

    /// <summary>A failed <see cref="Result"/>: the error's code and its message (written to be shown to a user).</summary>
    public static CallToolResult Failed(Error error)
    {
        var message = $"{error.Code}: {error.Message} Nothing was changed.";
        if (error == CommonErrors.ConcurrencyConflict)
            message += " Read the item again to get a fresh concurrencyToken, check what changed, then retry.";

        return Error(error.Code, message);
    }

    public const string MissingScopeErrorCode = "Mcp.ScopeMissing";

    /// <summary>The connection was approved for reading only (Phase 22): this tool changes data and needs <paramref name="scope"/>.</summary>
    public static CallToolResult MissingScope(string scope) => Error(
        MissingScopeErrorCode,
        $"{MissingScopeErrorCode}: this connection may only read. The tool changes data and needs the permission \"{scope}\". "
        + "Nothing was changed. The admin can connect again and tick \"Allow changes\".");

    /// <summary><paramref name="result"/> as a tool result: <paramref name="successMessage"/> or the error.</summary>
    public static CallToolResult From(Result result, string successMessage) =>
        result.IsSuccess ? Done(successMessage) : Failed(result.Error);

    /// <summary>The value as JSON, or the error.</summary>
    public static CallToolResult From<T>(Result<T> result) =>
        result.IsSuccess ? Ok(result.Value) : Failed(result.Error);

    private static CallToolResult Text(string text) => new() { Content = [new TextContentBlock { Text = text }] };

    private static CallToolResult Error(string code, string text) => new()
    {
        IsError = true,
        Content = [new TextContentBlock { Text = text }],
        Meta = new JsonObject { [ErrorCodeMetaKey] = code },
    };
}
