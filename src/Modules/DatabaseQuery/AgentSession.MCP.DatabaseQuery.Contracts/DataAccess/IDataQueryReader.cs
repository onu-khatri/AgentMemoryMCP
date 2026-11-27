using AgentSession.MCP.DatabaseQuery.Contracts.Query;

namespace AgentSession.MCP.DatabaseQuery.Contracts.DataAccess;

public interface IDataQueryReader
{
    Task<TableQueryResultDto> QueryAsync(QueryRequest request, CancellationToken ct);
}