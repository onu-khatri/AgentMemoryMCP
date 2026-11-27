using AgentSession.MCP.Core.Tooling;
using AgentSession.MCP.DatabaseQuery.Configuration;
using AgentSession.MCP.DatabaseQuery.Contracts.DataAccess;
using AgentSession.MCP.DatabaseQuery.Contracts.Query;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.DatabaseQuery.Sql;

public sealed class DataQueryReader(
    SqlConnectionResolver resolver,
    IOptions<SqlOptions> sqlOptions,
    ISqlSafetyGuard safetyGuard) : IDataQueryReader
{
    private readonly SqlConnectionResolver _resolver = resolver;
    private readonly IOptions<SqlOptions> _sqlOptions = sqlOptions;
    private readonly ISqlSafetyGuard _safetyGuard = safetyGuard;

    public Task<TableQueryResultDto> QueryAsync(QueryRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var opts = _sqlOptions.Value;

        if (!opts.TestDatabaseConfirmed)
            return Task.FromResult(TableQueryResultDto.Fail(
                ErrorCodes.TestDatabaseNotConfirmed,
                "Test database not confirmed. Confirm the target catalog is a test database, then set Sql:TestDatabaseConfirmed=true.",
                Validation("Sql:TestDatabaseConfirmed must be true before data queries run.")));

        if (string.IsNullOrWhiteSpace(request.Sql))
            return Task.FromResult(TableQueryResultDto.Fail(
                ErrorCodes.InvalidFilter,
                "'sql' is required.",
                Validation("'sql' is required.", null, "See the query_table_records tool description for the parameterized SQL contract.")));

        SqlBindResult bind;
        try
        {
            bind = _safetyGuard.ValidateAndBind(request.Sql, request.Parameters);
        }
        catch (SqlSafetyException ex)
        {
            return Task.FromResult(TableQueryResultDto.Fail(
                ex.Code,
                ex.Message,
                Validation(ex.Message, CorrectedExample(request))));
        }

        return QueryCoreAsync(bind, opts, ct);
    }

    private static object? CorrectedExample(QueryRequest request) =>
        new Dictionary<string, object?>
        {
            ["sql"] = request.Sql,
            ["parameters"] = request.Parameters ?? new Dictionary<string, object?>()
        };

    private static QueryValidationDto Validation(string message, object? example = null, string? hint = null) =>
        new()
        {
            Problem = message,
            CorrectedExample = example,
            Hint = (hint is null ? string.Empty : hint + " ") + "See the query_table_records tool description for the full contract."
        };

    private async Task<TableQueryResultDto> QueryCoreAsync(
        SqlBindResult bind, SqlOptions opts, CancellationToken ct)
    {
        var resolution = _resolver.Resolve();
        if (!resolution.IsResolved)
            return TableQueryResultDto.Fail(ErrorCodes.DatabaseUnavailable, resolution.Error ?? "unavailable");

        var rowCap = Math.Clamp(opts.DataQueryMaxRows, 1, 100000);

        try
        {
            await using var connection = new SqlConnection(resolution.ConnectionString);
            await connection.OpenAsync(ct);

            await using var cmd = new SqlCommand(bind.Sql, connection)
            {
                CommandTimeout = Math.Clamp(opts.DataQueryTimeoutSeconds, 1, 300)
            };
            cmd.Parameters.AddRange(bind.Parameters.ToArray());

            await using var reader = await cmd.ExecuteReaderAsync(ct);
            var columns = Enumerable.Range(0, reader.FieldCount).Select(reader.GetName).ToList();

            var rows = new List<Dictionary<string, object?>>();
            var truncated = false;
            while (await reader.ReadAsync(ct))
            {
                if (rows.Count >= rowCap)
                {
                    truncated = true;
                    break;
                }

                var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                foreach (var column in columns)
                {
                    var ordinal = reader.GetOrdinal(column);
                    row[column] = reader.IsDBNull(ordinal) ? null : reader.GetValue(ordinal);
                }

                rows.Add(row);
            }

            return TableQueryResultDto.Ok(null, null, columns, rows, resolution.Identity?.Catalog, rowCap, truncated);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (SqlException ex)
        {
            return TableQueryResultDto.Fail(ClassifySqlErrorNumber(ex.Number), FormatSqlException(ex));
        }
        catch (TimeoutException ex)
        {
            return TableQueryResultDto.Fail(ErrorCodes.QueryTimeout, $"Query timed out after {Math.Clamp(opts.DataQueryTimeoutSeconds, 1, 300)}s: {ex.Message}");
        }
        catch (InvalidOperationException ex) when (IsConnectionFailure(ex))
        {
            return TableQueryResultDto.Fail(ErrorCodes.DatabaseUnavailable, $"Connection error: {ex.Message}");
        }
        catch (Exception ex)
        {
            return TableQueryResultDto.Fail(ErrorCodes.QueryFailed, $"Query failed: {ExceptionDetails.Format(ex)}");
        }
    }

    internal static string ClassifySqlErrorNumber(int number) => number switch
    {
        -2 => ErrorCodes.QueryTimeout,
        -1 => ErrorCodes.DatabaseUnavailable,
        207 or 208 or 4104 => ErrorCodes.ObjectNotFound,
        4145 => ErrorCodes.InvalidFilter,
        245 or 8114 or 8115 => ErrorCodes.QueryFailed,
        _ => ErrorCodes.QueryFailed
    };

    private static string FormatSqlException(SqlException ex)
    {
        var details = ex.Errors.Count > 0
            ? string.Join("; ", ex.Errors.Cast<SqlError>().Select(e => $"[{e.Number}] {e.Message}"))
            : ex.Message;

        var location = ex.LineNumber > 0 ? $" (line {ex.LineNumber})" : string.Empty;

        return $"SQL Server error {ex.Number}: {details}{location}";
    }

    private static bool IsConnectionFailure(InvalidOperationException ex) =>
        ex.Message.Contains("Cannot access a disposed", StringComparison.OrdinalIgnoreCase) ||
        ex.Message.Contains("Connection is not open", StringComparison.OrdinalIgnoreCase);
}