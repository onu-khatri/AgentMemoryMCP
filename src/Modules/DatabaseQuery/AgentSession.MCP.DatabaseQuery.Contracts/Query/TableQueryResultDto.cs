namespace AgentSession.MCP.DatabaseQuery.Contracts.Query;

public sealed class TableQueryResultDto
{
    public bool Success { get; init; }
    public string? Schema { get; init; }
    public string? Table { get; init; }
    public IReadOnlyList<string> Columns { get; init; } = [];
    public IReadOnlyList<IReadOnlyDictionary<string, object?>> Rows { get; init; } = [];
    public string? DatabaseIdentity { get; init; }
    public int RowCap { get; init; }
    public bool Truncated { get; init; }
    public string? ErrorCode { get; init; }
    public string? ErrorMessage { get; init; }

    /// <summary>Structured corrective guidance present when a request could not be executed.</summary>
    public QueryValidationDto? Validation { get; init; }

    public static TableQueryResultDto Ok(string schema, string table, IReadOnlyList<string> columns, IReadOnlyList<IReadOnlyDictionary<string, object?>> rows, string? databaseIdentity, int rowCap, bool truncated = false) =>
        new() { Success = true, Schema = schema, Table = table, Columns = columns, Rows = rows, DatabaseIdentity = databaseIdentity, RowCap = rowCap, Truncated = truncated };

    public static TableQueryResultDto Fail(string code, string message, QueryValidationDto? validation = null) =>
        new() { Success = false, ErrorCode = code, ErrorMessage = message, Validation = validation };
}