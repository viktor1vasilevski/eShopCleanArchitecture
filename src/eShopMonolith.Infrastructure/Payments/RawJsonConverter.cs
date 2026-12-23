using System.Text.Json;
using System.Text.Json.Serialization;

namespace eShopMonolith.Infrastructure.Payments;

/// <summary>
/// Puts JSON that was already read successfully into other JSON byte by byte. Reading and writing it again could change a
/// space or an escape, and PayPal's signature covers those too.
/// </summary>
internal sealed class RawJsonConverter : JsonConverter<ReadOnlyMemory<byte>>
{
    public override ReadOnlyMemory<byte> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        throw new NotSupportedException();

    public override void Write(Utf8JsonWriter writer, ReadOnlyMemory<byte> value, JsonSerializerOptions options) =>
        writer.WriteRawValue(value.Span, skipInputValidation: true);
}
