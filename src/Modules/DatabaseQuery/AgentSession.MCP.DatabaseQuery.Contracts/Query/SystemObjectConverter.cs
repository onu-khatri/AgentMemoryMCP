using System.Text.Json;
using System.Text.Json.Serialization;

namespace AgentSession.MCP.DatabaseQuery.Contracts.Query;

/// <summary>
/// Converts JSON scalars bound to <see cref="object"/>-typed fields (like
/// <see cref="Predicate.Eq"/>) into their natural CLR primitives (int, long, double,
/// string, bool, Guid, DateTime) instead of a boxed <see cref="JsonElement"/>. This keeps
/// <c>SqlParameter</c> binding type-correct regardless of casing or number format.
/// </summary>
public sealed class SystemObjectConverter : JsonConverter<object>
{
    public override object? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.True:
                return true;
            case JsonTokenType.False:
                return false;
            case JsonTokenType.Number when reader.TryGetInt64(out var l):
                return l;
            case JsonTokenType.Number:
                return reader.GetDouble();
            case JsonTokenType.String when reader.TryGetDateTime(out var dt):
                return dt;
            case JsonTokenType.String when reader.TryGetGuid(out var g):
                return g;
            case JsonTokenType.String:
                return reader.GetString();
            case JsonTokenType.Null:
                return null;
            default:
                return JsonDocument.ParseValue(ref reader).RootElement.Clone();
        }
    }

    public override void Write(Utf8JsonWriter writer, object value, JsonSerializerOptions options)
    {
        if (value is null)
        {
            writer.WriteNullValue();
            return;
        }

        switch (value)
        {
            case bool b: writer.WriteBooleanValue(b); break;
            case int i: writer.WriteNumberValue(i); break;
            case long l: writer.WriteNumberValue(l); break;
            case double d: writer.WriteNumberValue(d); break;
            case string s: writer.WriteStringValue(s); break;
            case Guid g: writer.WriteStringValue(g); break;
            case DateTime dt: writer.WriteStringValue(dt); break;
            default: JsonSerializer.Serialize(writer, value, options); break;
        }
    }
}