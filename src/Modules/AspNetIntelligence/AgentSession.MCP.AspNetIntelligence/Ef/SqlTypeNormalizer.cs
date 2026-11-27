namespace AgentSession.MCP.AspNetIntelligence.Ef;

/// <summary>
/// Canonicalizes SQL Server store-type spellings so EF snapshot types and live catalog
/// types can be compared without alias/representation false positives.
/// </summary>
public static class SqlTypeNormalizer
{
    private static readonly HashSet<string> FixedSizeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "int", "bigint", "smallint", "tinyint", "bit",
        "money", "smallmoney", "datetime", "smalldatetime", "date",
        "uniqueidentifier", "xml", "sql_variant", "hierarchyid", "geography", "geometry",
        "json"
    };

    private static readonly HashSet<string> LengthTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "char", "varchar", "nchar", "nvarchar", "binary", "varbinary"
    };

    private static readonly HashSet<string> ScaleTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "datetime2", "datetimeoffset", "time"
    };

    public static string Canonicalize(string storeType)
    {
        if (string.IsNullOrWhiteSpace(storeType))
            return "unknown";

        var value = storeType.Trim().ToLowerInvariant().Replace(" ", string.Empty, StringComparison.Ordinal);
        var (baseType, arguments) = Parse(value);

        if (baseType is "timestamp" or "rowversion")
            return "rowversion";

        if (baseType == "sysname")
            return "nvarchar(128)";

        if (baseType == "image")
            return "varbinary(max)";

        if (baseType == "text")
            return "varchar(max)";

        if (baseType == "ntext")
            return "nvarchar(max)";

        if (baseType == "real")
            return "float(24)";

        if (baseType == "doubleprecision")
            return "float(53)";

        baseType = baseType switch
        {
            "integer" => "int",
            "dec" or "numeric" => "decimal",
            "bool" or "boolean" => "bit",
            "guid" => "uniqueidentifier",
            "character" => "char",
            "charactervarying" => "varchar",
            "nationalcharacter" => "nchar",
            "nationalcharactervarying" => "nvarchar",
            "binaryvarying" => "varbinary",
            _ => baseType
        };

        if (FixedSizeTypes.Contains(baseType))
            return baseType;

        if (LengthTypes.Contains(baseType))
        {
            var length = ParseLength(arguments);
            return $"{baseType}({length})";
        }

        if (ScaleTypes.Contains(baseType))
        {
            var scale = ParseInt(arguments, 0, 0, 7, 7);
            return $"{baseType}({scale})";
        }

        if (baseType == "float")
        {
            var precision = arguments.Count > 0 && int.TryParse(arguments[0], out var parsed)
                ? Math.Clamp(parsed, 1, 53)
                : 53;
            return $"float({precision})";
        }

        if (baseType == "decimal")
        {
            var precision = ParseInt(arguments, 0, 1, 38, 18);
            var scale = ParseInt(arguments, 1, 0, precision, 0);
            return $"decimal({precision},{scale})";
        }

        if (arguments.Count == 0)
            return baseType;

        return $"{baseType}({string.Join(',', arguments)})";
    }

    public static bool AreEquivalent(string left, string right, out bool representationalOnly)
    {
        var canonicalLeft = Canonicalize(left);
        var canonicalRight = Canonicalize(right);
        var equivalent = canonicalLeft.Equals(canonicalRight, StringComparison.OrdinalIgnoreCase);
        representationalOnly = equivalent &&
            !left.Trim().Equals(right.Trim(), StringComparison.OrdinalIgnoreCase);
        return equivalent;
    }

    private static string ParseLength(IReadOnlyList<string> arguments)
    {
        if (arguments.Count == 0)
            return "1";

        var value = arguments[0];
        if (value is "max" or "-1")
            return "max";

        if (int.TryParse(value, out var parsed))
            return Math.Max(1, parsed).ToString();

        return value;
    }

    private static int ParseInt(IReadOnlyList<string> arguments, int index, int minimum, int maximum, int fallback)
    {
        if (arguments.Count <= index || !int.TryParse(arguments[index], out var parsed))
            return fallback;

        return Math.Clamp(parsed, minimum, maximum);
    }

    private static (string BaseType, IReadOnlyList<string> Arguments) Parse(string value)
    {
        var open = value.IndexOf('(');
        if (open < 0 || value[^1] != ')')
            return (value, []);

        var baseType = value[..open];
        var args = value[(open + 1)..^1]
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return (baseType, args);
    }
}
