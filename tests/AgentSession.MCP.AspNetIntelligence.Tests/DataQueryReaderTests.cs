using AgentSession.MCP.DatabaseQuery.Configuration;
using AgentSession.MCP.DatabaseQuery.Contracts.Query;
using AgentSession.MCP.DatabaseQuery.Sql;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.AspNetIntelligence.Tests;

public class DataQueryReaderTests
{
    private static SqlOptions CreateSqlOptions(
        bool testDbConfirmed = true,
        string? connectionString = null,
        string allowedDestructive = "") =>
        new()
        {
            TestDatabaseConfirmed = testDbConfirmed,
            ConnectionString = connectionString,
            AllowedDestructiveCommands = allowedDestructive
        };

    private static DataQueryReader CreateReader(SqlOptions options)
    {
        var allowed = (options.AllowedDestructiveCommands ?? string.Empty)
            .Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return new DataQueryReader(
            new SqlConnectionResolver(Options.Create(options)),
            Options.Create(options),
            new SqlSafetyGuard(allowed));
    }

    private static QueryRequest Request(string sql, IReadOnlyDictionary<string, object?>? parameters = null) =>
        new() { Sql = sql, Parameters = parameters };

    [Fact]
    public async Task QueryAsync_TestDatabaseNotConfirmed_ReturnsFail()
    {
        var reader = CreateReader(CreateSqlOptions(testDbConfirmed: false));

        var result = await reader.QueryAsync(Request("SELECT 1"), CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal("test_database_not_confirmed", result.ErrorCode);
    }

    [Fact]
    public async Task QueryAsync_EmptySql_ReturnsFailWithValidation()
    {
        var reader = CreateReader(CreateSqlOptions());

        var result = await reader.QueryAsync(Request("   "), CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal("invalid_filter", result.ErrorCode);
        Assert.NotNull(result.Validation);
    }

    [Fact]
    public async Task QueryAsync_DestructiveSql_ReturnsFail()
    {
        var reader = CreateReader(CreateSqlOptions());

        var result = await reader.QueryAsync(Request("DELETE FROM dbo.T"), CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal("forbidden_by_policy", result.ErrorCode);
        Assert.NotNull(result.Validation);
    }

    [Fact]
    public async Task QueryAsync_MultiStatement_ReturnsInvalidStatement()
    {
        var reader = CreateReader(CreateSqlOptions());

        var result = await reader.QueryAsync(Request("SELECT 1; SELECT 2"), CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal("invalid_statement", result.ErrorCode);
        Assert.NotNull(result.Validation);
    }

    [Fact]
    public async Task QueryAsync_NoConnection_ReturnsUnavailable()
    {
        using var env = new EnvVarScope(SqlConnectionResolver.ConnectionStringEnvVar, null);
        var reader = CreateReader(CreateSqlOptions(connectionString: null));

        var result = await reader.QueryAsync(Request("SELECT * FROM dbo.T"), CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal("database_unavailable", result.ErrorCode);
    }

    [Fact]
    public async Task QueryAsync_NullRequest_ThrowsArgumentNull()
    {
        var reader = CreateReader(CreateSqlOptions());

        await Assert.ThrowsAsync<ArgumentNullException>(
            () => reader.QueryAsync(null!, CancellationToken.None));
    }

    [Theory]
    [InlineData(-2, "query_timeout")]
    [InlineData(-1, "database_unavailable")]
    [InlineData(207, "object_not_found")]
    [InlineData(208, "object_not_found")]
    [InlineData(4104, "object_not_found")]
    [InlineData(4145, "invalid_filter")]
    [InlineData(245, "query_failed")]
    public void ClassifySqlErrorNumber_MapsToActionableCode(int number, string expected)
    {
        Assert.Equal(expected, DataQueryReader.ClassifySqlErrorNumber(number));
    }

    private sealed class EnvVarScope : IDisposable
    {
        private readonly string _name;
        private readonly string? _original;

        public EnvVarScope(string name, string? value)
        {
            _name = name;
            _original = Environment.GetEnvironmentVariable(name);
            Environment.SetEnvironmentVariable(name, value);
        }

        public void Dispose() => Environment.SetEnvironmentVariable(_name, _original);
    }
}