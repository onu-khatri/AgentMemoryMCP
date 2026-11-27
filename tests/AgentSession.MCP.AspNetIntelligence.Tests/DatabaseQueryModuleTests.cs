using System.Reflection;
using AgentSession.MCP.DatabaseQuery.Capabilities;
using AgentSession.MCP.DatabaseQuery.Configuration;
using AgentSession.MCP.DatabaseQuery.Contracts.Capabilities;
using AgentSession.MCP.DatabaseQuery.Contracts.DataAccess;
using AgentSession.MCP.DatabaseQuery.Contracts.Query;
using AgentSession.MCP.DatabaseQuery.DependencyInjection;
using AgentSession.MCP.DatabaseQueryHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Server;

namespace AgentSession.MCP.AspNetIntelligence.Tests;

public class DatabaseQueryModuleTests
{
    [Fact]
    public void RegistrationDescriptor_ExposesExactly3Capabilities()
    {
        var descriptor = DatabaseQueryModuleRegistrationDescriptor.Value;

        Assert.Equal("database-query", descriptor.ModuleId);
        Assert.Equal(3, descriptor.Capabilities.Count);
        Assert.Equal(typeof(IDatabaseQueryCapabilities), Assert.Single(descriptor.CapabilityContracts));
    }

    [Fact]
    public void RegistrationDescriptor_HasUniqueOperationIds()
    {
        var ids = DatabaseQueryModuleRegistrationDescriptor.Value.Capabilities
            .Select(c => c.OperationId)
            .ToList();

        Assert.Equal(3, ids.Count);
        Assert.Equal(ids.Count, ids.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void RegistrationDescriptor_ExcludesMergedAndRemovedTools()
    {
        var ids = DatabaseQueryModuleRegistrationDescriptor.Value.Capabilities
            .Select(c => c.OperationId)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var removed in new[]
                 {
                     "get_service_health",
                     "get_active_database_identity",
                     "get_migrations_history_status",
                     "list_applied_migrations",
                     "execute_sql",
                     "execute_graphql",
                     "read_entities",
                     "read_entity",
                     "query_table_records_examples"
                 })
        {
            Assert.DoesNotContain(removed, ids);
        }
    }

    [Fact]
    public void ToolSurface_ExposesExactly3SurvivingTools()
    {
        var names = typeof(DatabaseQueryTools)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(method => method.GetCustomAttribute<McpServerToolAttribute>() is not null)
            .Select(method => method.GetCustomAttribute<McpServerToolAttribute>()!.Name)
            .ToHashSet(StringComparer.Ordinal);

        Assert.Equal(3, names.Count);
        foreach (var expected in new[] { "get_database_info", "query_table_records", "list_migrations" })
            Assert.Contains(expected, names);
    }

    [Fact]
    public async Task GetDatabaseInfo_Unresolved_ReturnsReachableFalseWithNullFacts()
    {
        using var env = new EnvVarScope(SqlConnectionResolver.ConnectionStringEnvVar, null);
        var capabilities = CreateCapabilities();

        var result = await capabilities.GetDatabaseInfo(CancellationToken.None);

        Assert.Null(result.Error);
        Assert.NotNull(result.Data);
        Assert.False(result.Data!.SqlReachable);
        Assert.Null(result.Data.Server);
        Assert.Null(result.Data.Catalog);
        Assert.Null(result.Data.AppliedMigrationCount);
        Assert.Null(result.Data.LatestAppliedMigrationId);
        Assert.False(result.Data.PendingDetectionAvailable);
        Assert.NotEmpty(result.Warnings);
    }

    [Fact]
    public async Task ListMigrations_Pending_ReturnsNotConfigured()
    {
        var result = await CreateCapabilities().ListMigrations("pending", null, null, CancellationToken.None);

        Assert.NotNull(result.Error);
        Assert.Equal("not_configured", result.Error!.Code);
    }

    [Fact]
    public async Task ListMigrations_InvalidState_ReturnsInvalidFilter()
    {
        var result = await CreateCapabilities().ListMigrations("bogus", null, null, CancellationToken.None);

        Assert.NotNull(result.Error);
        Assert.Equal("invalid_filter", result.Error!.Code);
    }

    [Fact]
    public async Task ListMigrations_NegativeOffset_ReturnsInvalidFilter()
    {
        var result = await CreateCapabilities().ListMigrations("applied", -1, null, CancellationToken.None);

        Assert.NotNull(result.Error);
        Assert.Equal("invalid_filter", result.Error!.Code);
    }

    [Theory]
    [InlineData("invalid_filter", "medium")]
    [InlineData("invalid_statement", "medium")]
    [InlineData("forbidden_by_policy", "medium")]
    [InlineData("query_failed", "low")]
    [InlineData("database_unavailable", "low")]
    public async Task QueryTableRecords_Failure_ConfidenceMatchesTaxonomy(string code, string expectedConfidence)
    {
        var options = Options.Create(new SqlOptions());
        var capabilities = new DatabaseQueryCapabilities(
            new SqlConnectionResolver(options),
            new FailingReader(TableQueryResultDto.Fail(code, "failure")),
            options);

        var result = await capabilities.QueryTableRecords(
            new QueryRequest { Sql = "SELECT 1" }, CancellationToken.None);

        Assert.NotNull(result.Error);
        Assert.Equal(code, result.Error!.Code);
        Assert.Equal(expectedConfidence, result.Confidence);
    }

    [Fact]
    public void AddDatabaseQueryModule_RegistersCapabilityContract()
    {
        using var provider = CreateProvider();

        Assert.NotNull(provider.GetService<IDatabaseQueryCapabilities>());
    }

    private static IDatabaseQueryCapabilities CreateCapabilities()
    {
        var provider = CreateProvider();
        return provider.GetRequiredService<IDatabaseQueryCapabilities>();
    }

    private static ServiceProvider CreateProvider()
    {
        var configuration = new ConfigurationBuilder().Build();
        var services = new ServiceCollection();
        services.AddDatabaseQueryModule(configuration);
        return services.BuildServiceProvider();
    }

    private sealed class FailingReader(TableQueryResultDto result) : IDataQueryReader
    {
        public Task<TableQueryResultDto> QueryAsync(QueryRequest request, CancellationToken ct) =>
            Task.FromResult(result);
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
