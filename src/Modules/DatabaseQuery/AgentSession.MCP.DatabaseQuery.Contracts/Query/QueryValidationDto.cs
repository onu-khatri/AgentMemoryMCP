namespace AgentSession.MCP.DatabaseQuery.Contracts.Query;

/// <summary>Structured guidance attached to a failed query so an agent can correct the request in one step.</summary>
public sealed class QueryValidationDto
{
    /// <summary>Top-level keys that were required but missing/blank (e.g. <c>["schema", "table"]</c>).</summary>
    public IReadOnlyList<string> MissingTopLevel { get; init; } = [];

    /// <summary>Human-readable explanation of exactly what was wrong.</summary>
    public string? Problem { get; init; }

    /// <summary>A minimal, corrected request for the call shape the agent attempted, keeping its valid values.</summary>
    public object? CorrectedExample { get; init; }

    /// <summary>One-line pointer (e.g. to the <c>query_table_records</c> description) when more contract detail is needed.</summary>
    public string? Hint { get; init; }
}