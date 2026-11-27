using System.ComponentModel;
using AgentSession.MCP.Core.Tooling;
using AgentSession.MCP.AspNetIntelligence.Contracts.DataAccess;
using AgentSession.MCP.Core.Relational;
using AgentSession.MCP.AspNetIntelligence.Contracts.Relational;
using ModelContextProtocol.Server;

namespace AgentSession.MCP.AspNetIntelligenceHost;

public sealed partial class AspNetIntelligenceTools
{
    // EF & snapshot

    [McpServerTool(Name = AspNetIntelligenceToolNames.ListDbContexts, ReadOnly = true, Destructive = false, Idempotent = true, Title = "List DbContexts")]
    [Description("Use to list discovered DbContexts (the snapshot owner plus registration-derived contexts) with their role and confidence level. Read-only.")]
    public ToolResult<IReadOnlyList<DbContextInfoDto>> ListDbContexts() => _schema.ListDbContexts();

    [McpServerTool(Name = AspNetIntelligenceToolNames.SearchEfEntities, ReadOnly = true, Destructive = false, Idempotent = true, Title = "Search EF entities")]
    [Description("Use to search the snapshot/EF entity model by table-name or entity-type substring and schema, with pagination. This is the canonical table search. Read-only.")]
    public ToolResult<IReadOnlyList<RelationalTableDto>> SearchEfEntities(string? query = null, string? schema = null, int pageSize = 25, int page = 1) =>
        _schema.SearchEfEntities(query, schema, pageSize, page);

    [McpServerTool(Name = AspNetIntelligenceToolNames.GetSnapshotInfo, ReadOnly = true, Destructive = false, Idempotent = true, Title = "Get snapshot info")]
    [Description("Use to read the loaded snapshot's identity, fingerprint, and aggregate schema counts (schemas, tables, columns, foreign keys, indexes) in one call. Read-only.")]
    public Task<ToolResult<SnapshotOverviewDto>> GetSnapshotInfo(CancellationToken cancellationToken = default) =>
        _schema.GetSnapshotInfo(cancellationToken);

    [McpServerTool(Name = AspNetIntelligenceToolNames.GetSnapshotTableSchema, ReadOnly = true, Destructive = false, Idempotent = true, Title = "Get snapshot table schema")]
    [Description("Use to read columns, primary key, foreign keys, and indexes for a single snapshot table, matched by schema and table name. This is the canonical single-table schema reader. Read-only.")]
    public ToolResult<RelationalTableDto?> GetSnapshotTableSchema(string schema, string table) => _schema.GetSnapshotTableSchema(schema, table);

    // Migrations & drift

    [McpServerTool(Name = AspNetIntelligenceToolNames.ListMigrations, ReadOnly = true, Destructive = false, Idempotent = true, Title = "List EF migrations")]
    [Description("Use to list compiled, applied, pending, or all EF migrations with paging. state accepts applied, pending, or all; pendingDetectionMode=compiled-vs-applied. Read-only.")]
    public Task<ToolResult<MigrationPageDto>> ListMigrations(
        string state = "applied", int offset = 0, int limit = 100, CancellationToken cancellationToken = default) =>
        _schema.ListMigrations(state, offset, limit, cancellationToken);

    [McpServerTool(Name = AspNetIntelligenceToolNames.CompareSchemaSources, ReadOnly = true, Destructive = false, Idempotent = true, Title = "Compare schema sources")]
    [Description("Use as the drift entry point to compare snapshot and live schemas. Returns the differences plus tablesCompared, columnsCompared, and sources so an empty result is self-evidencing. The host cannot compile the runtime EF model. Supported pair: left=snapshot, right=live. Read-only.")]
    public Task<ToolResult<SchemaComparisonResultDto>> CompareSchemaSources(
        string left, string right, string? schema = null, string? table = null, CancellationToken cancellationToken = default) =>
        _schema.CompareSchemaSources(left, right, schema, table, cancellationToken);
}

