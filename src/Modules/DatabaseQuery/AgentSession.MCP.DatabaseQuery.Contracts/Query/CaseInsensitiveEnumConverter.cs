using System.Text.Json;
using System.Text.Json.Serialization;

namespace AgentSession.MCP.DatabaseQuery.Contracts.Query;

/// <summary>
/// Reads enum values case-insensitively so agent-supplied JSON like <c>"equals"</c>,
/// <c>"GreaterThanOrEqual"</c>, or <c>"fullOuter"</c> all bind to the correct member. Writes in
/// camelCase for a stable wire format. Rejects numeric integers.
/// </summary>
public sealed class CaseInsensitiveEnumConverter<TEnum> : JsonConverter<TEnum>
    where TEnum : struct, Enum
{
    private static readonly Type EnumType = typeof(TEnum);
    private static readonly string[] Names = Enum.GetNames<TEnum>();

    public override TEnum Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
            throw new JsonException($"Enum value for {EnumType.Name} must be a string.");

        var value = reader.GetString();
        if (string.IsNullOrWhiteSpace(value))
            throw new JsonException($"Enum value for {EnumType.Name} must not be empty.");

        // Case-insensitive match against the declared member names.
        foreach (var name in Names)
        {
            if (string.Equals(name, value, StringComparison.OrdinalIgnoreCase))
                return Enum.Parse<TEnum>(name, ignoreCase: false);
        }

        throw new JsonException(
            $"'{value}' is not a valid {EnumType.Name}. Allowed values: {string.Join(", ", Names)}.");
    }

    public override void Write(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options)
    {
        var name = value.ToString();
        writer.WriteStringValue(char.ToLowerInvariant(name[0]) + name[1..]);
    }
}