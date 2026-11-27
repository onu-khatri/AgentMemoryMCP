using AgentSession.MCP.Core.Tooling;
using Microsoft.Data.SqlClient;
using System.Collections;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AgentSession.MCP.DatabaseQuery.Sql;

/// <summary>Thrown when a SQL request fails the safety gate.</summary>
public sealed class SqlSafetyException(string message, string code = ErrorCodes.InvalidFilter)
    : Exception(message)
{
    public string Code { get; } = code;
}

/// <summary>The product of validating and binding a SQL request.</summary>
public sealed record SqlBindResult(
    string Sql,
    IReadOnlyList<SqlParameter> Parameters);

/// <summary>Safety rules for the raw-SQL gate.</summary>
public interface ISqlSafetyGuard
{
    SqlBindResult ValidateAndBind(string sql, IReadOnlyDictionary<string, object?>? parameters);
}

/// <summary>
/// Validates that raw SQL is a single, non-destructive statement and binds <c>@name</c> placeholders
/// to typed <see cref="SqlParameter"/> values (never string concatenation). List-valued parameters
/// expand to <c>@name_0, @name_1, ...</c> for IN clauses.
/// </summary>
public sealed class SqlSafetyGuard(IReadOnlyList<string> allowedDestructiveCommands) : ISqlSafetyGuard
{
    private static readonly string[] ForbiddenKeywords =
    [
        "INSERT", "UPDATE", "DELETE", "MERGE", "DROP", "TRUNCATE", "ALTER", "GRANT", "REVOKE",
        "EXEC", "EXECUTE", "CALL", "DBCC", "USE", "INTO", "CREATE"
    ];

    private readonly HashSet<string> _allowed = new(allowedDestructiveCommands, StringComparer.OrdinalIgnoreCase);

    public SqlBindResult ValidateAndBind(string sql, IReadOnlyDictionary<string, object?>? parameters)
    {
        ArgumentNullException.ThrowIfNull(sql);

        var stripped = StripCommentsAndLiterals(sql);
        var statements = SplitStatements(sql);

        if (statements.Count != 1)
            throw new SqlSafetyException("Exactly one statement is required; multiple statements are blocked.", ErrorCodes.InvalidStatement);

        var statement = statements[0].Trim();
        if (statement.Length == 0)
            throw new SqlSafetyException("SQL is empty.", ErrorCodes.InvalidFilter);

        var firstKeyword = FirstKeyword(statement);
        if (!firstKeyword.Equals("SELECT", StringComparison.OrdinalIgnoreCase) &&
            !firstKeyword.Equals("WITH", StringComparison.OrdinalIgnoreCase))
        {
            if (!_allowed.Contains(firstKeyword))
            {
                var code = ForbiddenKeywords.Any(k => k.Equals(firstKeyword, StringComparison.OrdinalIgnoreCase))
                    ? ErrorCodes.ForbiddenByPolicy
                    : ErrorCodes.InvalidStatement;
                throw new SqlSafetyException(
                    $"'{firstKeyword}' is not a read-only SELECT and is not in the allowed destructive-commands allow-list.",
                    code);
            }
        }

        foreach (var keyword in ForbiddenKeywords)
        {
            if (_allowed.Contains(keyword))
                continue;

            // INTO is a sub-token of INSERT; when INSERT is allow-listed, accept INTO as part of it.
            if (keyword.Equals("INTO", StringComparison.OrdinalIgnoreCase) && _allowed.Contains("INSERT"))
                continue;

            if (ContainsKeyword(stripped, keyword))
                throw new SqlSafetyException($"'{keyword}' is blocklisted for raw SQL.", ErrorCodes.ForbiddenByPolicy);
        }

        var @params = new List<SqlParameter>();
        var replacements = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (rawName, value) in parameters ?? new Dictionary<string, object?>())
        {
            if (string.IsNullOrWhiteSpace(rawName))
                continue;

            var name = rawName.TrimStart('@').Trim();
            if (name.Length == 0)
                continue;

            if (TryGetListItems(name, value, out var items))
            {
                var names = new List<string>(items.Count);
                for (var i = 0; i < items.Count; i++)
                {
                    var parameterName = $"{name}_{i}";
                    names.Add("@" + parameterName);
                    @params.Add(new SqlParameter("@" + parameterName, NormalizeValue(items[i])));
                }

                replacements[name] = string.Join(", ", names);
            }
            else
            {
                @params.Add(new SqlParameter("@" + name, NormalizeValue(value)));
            }
        }

        var expandedSql = RewriteListPlaceholders(statement, replacements);
        return new SqlBindResult(expandedSql, @params);
    }

    private static bool TryGetListItems(string name, object? value, out IReadOnlyList<object?> items)
    {
        items = [];

        if (value is null || value is string || value is byte[])
            return false;

        if (value is JsonElement element)
        {
            if (element.ValueKind != JsonValueKind.Array)
                return false;

            var list = new List<object?>();
            foreach (var item in element.EnumerateArray())
            {
                if (item.ValueKind is JsonValueKind.Array or JsonValueKind.Object)
                    throw new SqlSafetyException(
                        $"Parameter '@{name}' contains a nested list or object; only flat scalar lists are supported.");

                list.Add(item);
            }

            if (list.Count == 0)
                throw new SqlSafetyException(
                    $"Parameter '@{name}' is an empty list; IN lists require at least one value.");

            items = list;
            return true;
        }

        if (value is IDictionary)
            return false;

        if (value is IEnumerable enumerable)
        {
            var list = new List<object?>();
            foreach (var item in enumerable)
            {
                if (IsNestedValue(item))
                    throw new SqlSafetyException(
                        $"Parameter '@{name}' contains a nested list or object; only flat scalar lists are supported.");

                list.Add(item);
            }

            if (list.Count == 0)
                throw new SqlSafetyException(
                    $"Parameter '@{name}' is an empty list; IN lists require at least one value.");

            items = list;
            return true;
        }

        return false;
    }

    private static bool IsNestedValue(object? item) => item switch
    {
        null => false,
        string => false,
        byte[] => false,
        JsonElement element => element.ValueKind is JsonValueKind.Array or JsonValueKind.Object,
        IDictionary => true,
        IEnumerable => true,
        _ => false
    };

    private static string RewriteListPlaceholders(
        string sql, IReadOnlyDictionary<string, string> replacements)
    {
        if (replacements.Count == 0)
            return sql;

        var builder = new StringBuilder(sql.Length);
        var i = 0;

        while (i < sql.Length)
        {
            var c = sql[i];

            if (c == '\'')
            {
                CopyQuoted(sql, ref i, builder, '\'');
                continue;
            }

            if (c == '"')
            {
                CopyQuoted(sql, ref i, builder, '"');
                continue;
            }

            if (c == '[')
            {
                CopyBracketed(sql, ref i, builder);
                continue;
            }

            if (c == '-' && i + 1 < sql.Length && sql[i + 1] == '-')
            {
                CopyLineComment(sql, ref i, builder);
                continue;
            }

            if (c == '/' && i + 1 < sql.Length && sql[i + 1] == '*')
            {
                CopyBlockComment(sql, ref i, builder);
                continue;
            }

            if (c == '@')
            {
                if (i + 1 < sql.Length && sql[i + 1] == '@')
                {
                    builder.Append(sql, i, 2);
                    i += 2;
                    continue;
                }

                var start = i;
                i++;
                var nameStart = i;
                while (i < sql.Length && IsIdentifierChar(sql[i]))
                    i++;

                var name = sql[nameStart..i];
                if (name.Length > 0 && replacements.TryGetValue(name, out var expanded))
                    builder.Append(expanded);
                else
                    builder.Append(sql, start, i - start);

                continue;
            }

            builder.Append(c);
            i++;
        }

        return builder.ToString();
    }

    private static void CopyQuoted(string sql, ref int i, StringBuilder builder, char quote)
    {
        builder.Append(sql[i]);
        i++;

        while (i < sql.Length)
        {
            builder.Append(sql[i]);
            if (sql[i] == quote)
            {
                if (i + 1 < sql.Length && sql[i + 1] == quote)
                {
                    builder.Append(sql[i + 1]);
                    i += 2;
                    continue;
                }

                i++;
                return;
            }

            i++;
        }
    }

    private static void CopyBracketed(string sql, ref int i, StringBuilder builder)
    {
        builder.Append(sql[i]);
        i++;

        while (i < sql.Length)
        {
            builder.Append(sql[i]);
            if (sql[i] == ']')
            {
                if (i + 1 < sql.Length && sql[i + 1] == ']')
                {
                    builder.Append(sql[i + 1]);
                    i += 2;
                    continue;
                }

                i++;
                return;
            }

            i++;
        }
    }

    private static void CopyLineComment(string sql, ref int i, StringBuilder builder)
    {
        while (i < sql.Length && sql[i] != '\r' && sql[i] != '\n')
        {
            builder.Append(sql[i]);
            i++;
        }
    }

    private static void CopyBlockComment(string sql, ref int i, StringBuilder builder)
    {
        var depth = 0;

        while (i < sql.Length)
        {
            if (sql[i] == '/' && i + 1 < sql.Length && sql[i + 1] == '*')
            {
                builder.Append(sql, i, 2);
                i += 2;
                depth++;
                continue;
            }

            if (sql[i] == '*' && i + 1 < sql.Length && sql[i + 1] == '/')
            {
                builder.Append(sql, i, 2);
                i += 2;
                depth--;
                if (depth == 0)
                    return;
                continue;
            }

            builder.Append(sql[i]);
            i++;
        }
    }

    private static bool IsIdentifierChar(char c) => char.IsLetterOrDigit(c) || c == '_';

    private static string FirstKeyword(string statement)
    {
        var match = Regex.Match(statement, @"^\(*\s*([A-Za-z]+)");
        return match.Success ? match.Groups[1].Value : string.Empty;
    }

    private static List<string> SplitStatements(string sql)
    {
        // Split on statement terminators outside string literals and bracket/quote regions.
        var result = new List<string>();
        var current = new StringBuilder();
        var inSingle = false;
        var inBracket = false;

        for (var i = 0; i < sql.Length; i++)
        {
            var c = sql[i];
            if (c == '\'' && !inBracket)
            {
                inSingle = !inSingle;
                current.Append(c);
            }
            else if (c == '[')
            {
                inBracket = true;
                current.Append(c);
            }
            else if (c == ']')
            {
                inBracket = false;
                current.Append(c);
            }
            else if (c == ';' && !inSingle && !inBracket)
            {
                result.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }

        if (current.Length > 0)
            result.Add(current.ToString());

        return result;
    }

    private static string StripCommentsAndLiterals(string sql)
    {
        var noBlock = Regex.Replace(sql, @"/\*.*?\*/", " ", RegexOptions.Singleline);
        var noLine = Regex.Replace(noBlock, @"--[^\r\n]*", " ");
        return Regex.Replace(noLine, @"'[^']*'", "''", RegexOptions.Singleline);
    }

    private static bool ContainsKeyword(string stripped, string keyword)
    {
        return Regex.IsMatch(stripped, $@"\b{Regex.Escape(keyword)}\b", RegexOptions.IgnoreCase);
    }

    private static object? NormalizeValue(object? value)
    {
        if (value is null)
            return DBNull.Value;

        if (value is JsonElement element)
        {
            switch (element.ValueKind)
            {
                case JsonValueKind.True: return true;
                case JsonValueKind.False: return false;
                case JsonValueKind.Null: return DBNull.Value;
                case JsonValueKind.Number when element.TryGetInt64(out var l): return l;
                case JsonValueKind.Number: return element.GetDouble();
                case JsonValueKind.String when element.TryGetGuid(out var g): return g;
                case JsonValueKind.String: return element.GetString();
                default: return element.GetRawText();
            }
        }

        return value;
    }
}
