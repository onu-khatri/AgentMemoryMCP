using AgentSession.MCP.Core.Relational;

namespace AgentSession.MCP.DatabaseQuery.Contracts.DataAccess;

public sealed record TableDescriptionResult(RelationalTableDto? Table, string? Error)
{
    public static TableDescriptionResult Ok(RelationalTableDto table) => new(table, null);

    public static TableDescriptionResult Missing() => new(null, null);

    public static TableDescriptionResult Failed(string error) => new(null, error);
}