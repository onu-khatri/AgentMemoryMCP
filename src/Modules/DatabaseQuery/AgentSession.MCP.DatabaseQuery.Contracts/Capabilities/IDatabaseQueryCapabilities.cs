using AgentSession.MCP.Core.Tooling;
using AgentSession.MCP.DatabaseQuery.Contracts.Query;
using AgentSession.MCP.DatabaseQuery.Contracts.Service;

namespace AgentSession.MCP.DatabaseQuery.Contracts.Capabilities;

public interface IDatabaseQueryCapabilities
{
    Task<ToolResult<DatabaseInfoDto>> GetDatabaseInfo(CancellationToken cancellationToken);

    Task<ToolResult<TableQueryResultDto>> QueryTableRecords(QueryRequest request, CancellationToken cancellationToken);

    Task<ToolResult<MigrationListDto>> ListMigrations(
        string state, int? offset, int? limit, CancellationToken cancellationToken);
}
