using System.Text.Json;

namespace AgentSession.MCP.DatabaseQuery.Contracts.Query;

/// <summary>
/// A read-only, parameterized SQL request. <see cref="Sql"/> contains raw T-SQL with <c>@name</c>
/// placeholders for values; <see cref="Parameters"/> supplies the values, each bound as a typed
/// <see cref="System.Data.SqlClient.SqlParameter"/> (never string-concatenated). The server rejects
/// destructive or multi-statement SQL before execution.
/// </summary>
public sealed class QueryRequest
{
    /// <summary>Raw T-SQL (e.g. a single SELECT) with <c>@name</c> placeholders for every value.</summary>
    public string Sql { get; init; } = string.Empty;

    /// <summary>Named values keyed by their placeholder name (without the leading <c>@</c>).</summary>
    public IReadOnlyDictionary<string, object?>? Parameters { get; init; }
}