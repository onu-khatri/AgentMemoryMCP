using AgentSession.MCP.Core.Tooling;
using AgentSession.MCP.DatabaseQuery.Configuration;
using AgentSession.MCP.DatabaseQuery.Contracts.Capabilities;
using AgentSession.MCP.DatabaseQuery.Contracts.DataAccess;
using AgentSession.MCP.DatabaseQuery.Contracts.Query;
using AgentSession.MCP.DatabaseQuery.Contracts.Service;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.DatabaseQuery.Capabilities;

internal sealed class DatabaseQueryCapabilities(
    SqlConnectionResolver resolver,
    IDataQueryReader dataQueryReader,
    IOptions<SqlOptions> sqlOptions) : IDatabaseQueryCapabilities
{
    private const string HistorySql = "SELECT MigrationId FROM [__EFMigrationsHistory] ORDER BY MigrationId;";

    private const string HistorySummarySql =
        "SELECT COUNT_BIG(*) AS AppliedCount, MAX(MigrationId) AS LatestMigrationId FROM [__EFMigrationsHistory];";

    private readonly SqlConnectionResolver _resolver = resolver;
    private readonly IDataQueryReader _dataQueryReader = dataQueryReader;
    private readonly SqlOptions _sqlOptions = sqlOptions.Value;

    public async Task<ToolResult<DatabaseInfoDto>> GetDatabaseInfo(CancellationToken ct = default)
    {
        var resolution = _resolver.Resolve();
        var probe = await _resolver.CanConnectAsync(5, ct);

        var warnings = new List<string>();
        if (probe.Error is not null)
            warnings.Add(probe.Error);

        int? appliedCount = null;
        string? latestMigrationId = null;
        var reachable = probe.Reachable && resolution.IsResolved;

        if (reachable)
        {
            try
            {
                await using var connection = new SqlConnection(resolution.ConnectionString);
                await connection.OpenAsync(ct);
                await using var cmd = new SqlCommand(HistorySummarySql, connection);
                await using var reader = await cmd.ExecuteReaderAsync(ct);
                if (await reader.ReadAsync(ct))
                {
                    appliedCount = reader.IsDBNull(0) ? null : checked((int)reader.GetInt64(0));
                    latestMigrationId = reader.IsDBNull(1) ? null : reader.GetString(1);
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                warnings.Add($"Migration history read failed: {ExceptionDetails.Format(ex)}");
            }
        }

        var info = new DatabaseInfoDto(
            resolution.Identity?.Server,
            resolution.Identity?.Catalog,
            resolution.Identity?.UsesIntegratedSecurity ?? false,
            reachable,
            appliedCount,
            latestMigrationId,
            PendingDetectionAvailable: false,
            PendingDetectionMode: "applied-history-only");

        return ToolResult<DatabaseInfoDto>.Ok(
            info,
            reachable ? "sql-live" : "mcp-server",
            databaseIdentity: resolution.Identity?.Catalog,
            warnings: warnings.Count == 0 ? null : warnings);
    }

    public async Task<ToolResult<TableQueryResultDto>> QueryTableRecords(
        QueryRequest request, CancellationToken ct = default)
    {
        var result = await _dataQueryReader.QueryAsync(request, ct);

        if (!result.Success)
        {
            var code = result.ErrorCode ?? ErrorCodes.QueryFailed;
            return ToolResult<TableQueryResultDto>.Fail(
                code,
                result.ErrorMessage ?? "Query failed.",
                "sql-live",
                ConfidenceFor(code));
        }

        return ToolResult<TableQueryResultDto>.Ok(
            result,
            "sql-live",
            databaseIdentity: result.DatabaseIdentity,
            truncated: result.Truncated);
    }

    public async Task<ToolResult<MigrationListDto>> ListMigrations(
        string state, int? offset, int? limit, CancellationToken ct = default)
    {
        if (!Enum.TryParse<MigrationState>(state, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
        {
            return ToolResult<MigrationListDto>.Fail(
                ErrorCodes.InvalidFilter,
                "state must be one of: applied, pending, all.",
                "mcp-server",
                ConfidenceFor(ErrorCodes.InvalidFilter));
        }

        if (parsed == MigrationState.Pending)
        {
            return ToolResult<MigrationListDto>.Fail(
                ErrorCodes.NotConfigured,
                "Pending migration detection requires a configured EF migrations source; this host only reads applied migrations.",
                "migrations",
                ConfidenceFor(ErrorCodes.NotConfigured));
        }

        var effectiveOffset = offset ?? 0;
        if (effectiveOffset < 0)
            return ToolResult<MigrationListDto>.Fail(
                ErrorCodes.InvalidFilter,
                "offset must be zero or greater.",
                "mcp-server",
                ConfidenceFor(ErrorCodes.InvalidFilter));

        var maxRows = Math.Clamp(_sqlOptions.MigrationPageMaxRows, 1, 1000);
        var effectiveLimit = Math.Clamp(limit ?? 100, 1, maxRows);

        var resolution = _resolver.Resolve();
        if (!resolution.IsResolved)
            return ToolResult<MigrationListDto>.Fail(
                ErrorCodes.DatabaseUnavailable,
                resolution.Error ?? "unavailable",
                "migrations",
                ConfidenceFor(ErrorCodes.DatabaseUnavailable));

        try
        {
            var applied = await ReadAppliedMigrationsAsync(resolution.ConnectionString!, ct);
            var total = applied.Count;
            var latest = total == 0 ? null : applied[^1];
            var page = applied.Skip(effectiveOffset).Take(effectiveLimit).ToList();

            var dto = new MigrationListDto(
                parsed.ToString().ToLowerInvariant(),
                total,
                effectiveOffset,
                effectiveLimit,
                page,
                total,
                latest,
                PendingDetectionAvailable: false,
                PendingDetectionMode: "applied-history-only");

            IReadOnlyList<string>? warnings = parsed == MigrationState.All
                ? ["Pending migration detection is not configured; only applied migrations are returned."]
                : null;

            return ToolResult<MigrationListDto>.Ok(
                dto, "sql-live", databaseIdentity: resolution.Identity?.Catalog, warnings: warnings);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return ToolResult<MigrationListDto>.Fail(
                ErrorCodes.DatabaseUnavailable,
                $"SQL query failed: {ExceptionDetails.Format(ex)}",
                "migrations",
                ConfidenceFor(ErrorCodes.DatabaseUnavailable));
        }
    }

    private static string ConfidenceFor(string code) => code switch
    {
        ErrorCodes.InvalidFilter or ErrorCodes.InvalidStatement or ErrorCodes.ForbiddenByPolicy
            or ErrorCodes.TestDatabaseNotConfirmed or ErrorCodes.NotConfigured => "medium",
        _ => "low"
    };

    private static async Task<List<string>> ReadAppliedMigrationsAsync(string connectionString, CancellationToken ct)
    {
        var applied = new List<string>();
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var cmd = new SqlCommand(HistorySql, connection);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            applied.Add(reader.GetString(0));
        }

        return applied;
    }
}

