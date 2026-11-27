using AgentSession.MCP.Core.Tooling;
using AgentSession.MCP.DatabaseQuery.Contracts.DataAccess;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.DatabaseQuery.Configuration;

public sealed class SqlConnectionResolver(IOptions<SqlOptions> sqlOptions) : ISqlConnectionResolver
{
    /// <summary>Shared env var used by the SQL MCP hosts.</summary>
    public const string ConnectionStringEnvVar = "MSSQL_CONNECTION_STRING";

    private readonly SqlOptions _sqlOptions = sqlOptions.Value;

    public ConnectionResolution Resolve()
    {
        var raw = _sqlOptions.ConnectionString ?? Environment.GetEnvironmentVariable(ConnectionStringEnvVar);
        if (string.IsNullOrWhiteSpace(raw))
            return ConnectionResolution.Unavailable($"{ConnectionStringEnvVar} environment variable is not set");

        var builder = new SqlConnectionStringBuilder(raw);
        if (!string.IsNullOrWhiteSpace(_sqlOptions.ServerOverride))
            builder.DataSource = _sqlOptions.ServerOverride;

        var identity = new DatabaseIdentity(
            Server: builder.DataSource,
            Catalog: builder.InitialCatalog,
            UsesIntegratedSecurity: builder.IntegratedSecurity);

        return ConnectionResolution.Resolved(builder.ConnectionString, identity);
    }

    /// <summary>Performs a real round-trip (open) to verify SQL Server is reachable, distinct from connection-string resolution.</summary>
    public async Task<ConnectionProbe> CanConnectAsync(int timeoutSeconds = 5, CancellationToken ct = default)
    {
        var resolution = Resolve();
        if (!resolution.IsResolved)
            return ConnectionProbe.Unreachable(resolution.Error);

        try
        {
            var probe = new SqlConnectionStringBuilder(resolution.ConnectionString) { ConnectTimeout = timeoutSeconds };
            await using var connection = new SqlConnection(probe.ConnectionString);
            await connection.OpenAsync(ct);
            return ConnectionProbe.Ok();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return ConnectionProbe.Unreachable(ExceptionDetails.Format(ex));
        }
    }
}