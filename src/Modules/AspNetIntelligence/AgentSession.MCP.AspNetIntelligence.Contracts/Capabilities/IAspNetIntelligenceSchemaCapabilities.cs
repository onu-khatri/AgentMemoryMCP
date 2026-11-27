using AgentSession.MCP.Core.Tooling;
using AgentSession.MCP.AspNetIntelligence.Contracts.DataAccess;
using AgentSession.MCP.Core.Relational;
using AgentSession.MCP.AspNetIntelligence.Contracts.Relational;

namespace AgentSession.MCP.AspNetIntelligence.Contracts.Capabilities;

public interface IAspNetIntelligenceSchemaCapabilities
{
    ToolResult<IReadOnlyList<DbContextInfoDto>> ListDbContexts();

    ToolResult<IReadOnlyList<RelationalTableDto>> SearchEfEntities(string? query, string? schema, int pageSize, int page);

    Task<ToolResult<SnapshotOverviewDto>> GetSnapshotInfo(CancellationToken cancellationToken);

    Task<ToolResult<MigrationPageDto>> ListMigrations(string state, int offset, int limit, CancellationToken cancellationToken);

    Task<ToolResult<SchemaComparisonResultDto>> CompareSchemaSources(
        string left, string right, string? schema, string? table, CancellationToken cancellationToken);

    ToolResult<RelationalTableDto?> GetSnapshotTableSchema(string schema, string table);
}
