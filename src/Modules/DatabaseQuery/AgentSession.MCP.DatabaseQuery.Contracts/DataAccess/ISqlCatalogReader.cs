namespace AgentSession.MCP.DatabaseQuery.Contracts.DataAccess;

public interface ISqlCatalogReader
{
    Task<TableDescriptionResult> DescribeTableAsync(string schema, string table, CancellationToken ct);
}