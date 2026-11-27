using System.ComponentModel;
using AgentSession.MCP.Core.Tooling;
using AgentSession.MCP.DatabaseQuery.Contracts.Capabilities;
using AgentSession.MCP.DatabaseQuery.Contracts.Query;
using AgentSession.MCP.DatabaseQuery.Contracts.Service;
using ModelContextProtocol.Server;

namespace AgentSession.MCP.DatabaseQueryHost;

/// <summary>
/// Live SQL Server database-query MCP tool surface: consolidated identity/health/migration facts,
/// structured read-only SELECT, and bounded migration history reads against the confirmed test database.
/// </summary>
public sealed class DatabaseQueryTools(IDatabaseQueryCapabilities query)
{
    private readonly IDatabaseQueryCapabilities _query = query;

    [McpServerTool(Name = DatabaseQueryToolNames.GetDatabaseInfo, ReadOnly = true, Destructive = false, Idempotent = true, Title = "Database info")]
    [Description("Use to read the resolved SQL Server database identity (server, catalog, integrated-security flag), real SQL reachability, applied migration count, and latest applied migration id in one call, plus pendingDetectionMode=applied-history-only. Never exposes the connection string. When SQL is unreachable, identity is still returned when resolvable and the migration facts are null with a warning. Read-only.")]
    public Task<ToolResult<DatabaseInfoDto>> GetDatabaseInfo(CancellationToken cancellationToken = default) =>
        _query.GetDatabaseInfo(cancellationToken);

    [McpServerTool(Name = DatabaseQueryToolNames.QueryTableRecords, ReadOnly = true, Destructive = false, Idempotent = true, Title = "Query table records")]
    [Description("Use to run a single read-only SELECT against the confirmed test database with typed named-placeholder parameters. Request: { sql, parameters }. Every value must use an @name placeholder and be supplied under parameters; the server binds typed parameters (never string concatenation) and rejects multi-statement or destructive SQL (INSERT/UPDATE/DELETE/MERGE/DROP/TRUNCATE/ALTER/CREATE/EXEC/etc.) unless explicitly allow-listed via Sql:AllowedDestructiveCommands. List-valued parameters expand for IN clauses (e.g. parameters {\"ids\":[3,4]} with WHERE Id IN (@ids)). Alias duplicate output columns (e.g. AS CustomerCode). To discover tables and columns, query sys.tables/sys.columns or INFORMATION_SCHEMA through this same tool. The configured row cap is enforced; truncated=true means more rows existed. Example: { \"sql\": \"SELECT TOP (@n) l.Id AS LoanId, c.Code AS CustomerCode FROM loan.B_Loan l LEFT JOIN core.S_Customer c ON l.CustomerId = c.Id WHERE l.Id = @loanId\", \"parameters\": { \"n\": 25, \"loanId\": 2 } }. Read-only.")]
    public Task<ToolResult<TableQueryResultDto>> QueryTableRecords(
        QueryRequest request, CancellationToken cancellationToken = default) =>
        _query.QueryTableRecords(request, cancellationToken);

    [McpServerTool(Name = DatabaseQueryToolNames.ListMigrations, ReadOnly = true, Destructive = false, Idempotent = true, Title = "List migrations")]
    [Description("Use to list applied migration ids from __EFMigrationsHistory with bounded paging. state is applied (default) or all; pending is not configured in this host and returns not_configured; pendingDetectionMode=applied-history-only. all returns applied ids plus a warning that pending detection is unavailable. offset defaults to 0; limit defaults to 100 and is clamped by Sql:MigrationPageMaxRows. Read-only.")]
    public Task<ToolResult<MigrationListDto>> ListMigrations(
        string state = "applied", int? offset = null, int? limit = null, CancellationToken cancellationToken = default) =>
        _query.ListMigrations(state, offset, limit, cancellationToken);
}

