using AgentSession.MCP.DatabaseQuery.Configuration;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.AspNetIntelligence.Tests;

public class SqlConnectionResolverTests
{
    [Fact]
    public void Resolve_UsesPerClientConnectionString()
    {
        var resolver = new SqlConnectionResolver(Options.Create(new SqlOptions
        {
            ConnectionString = "Data Source=server-a;Initial Catalog=catalog;Integrated Security=True"
        }));

        var resolution = resolver.Resolve();

        Assert.True(resolution.IsResolved);
        Assert.Equal("server-a", resolution.Identity!.Server);
        Assert.Equal("catalog", resolution.Identity.Catalog);
    }

    [Fact]
    public void Resolve_AppliesServerOverrideToPerClientConnectionString()
    {
        var resolver = new SqlConnectionResolver(Options.Create(new SqlOptions
        {
            ConnectionString = "Data Source=server-a;Initial Catalog=catalog;Integrated Security=True",
            ServerOverride = "TLG-PF5R29H7"
        }));

        var resolution = resolver.Resolve();

        Assert.Equal("TLG-PF5R29H7", resolution.Identity!.Server);
    }

    [Fact]
    public void Resolve_FallsBackToEnvironmentVariable()
    {
        using var env = new EnvVarScope(SqlConnectionResolver.ConnectionStringEnvVar,
            "Data Source=server-b;Initial Catalog=catalog;Integrated Security=True");
        var resolver = new SqlConnectionResolver(Options.Create(new SqlOptions { ConnectionString = null }));

        var resolution = resolver.Resolve();

        Assert.True(resolution.IsResolved);
        Assert.Equal("server-b", resolution.Identity!.Server);
    }

    [Fact]
    public void Resolve_WithoutConnectionString_IsUnavailable()
    {
        using var env = new EnvVarScope(SqlConnectionResolver.ConnectionStringEnvVar, null);
        var resolver = new SqlConnectionResolver(Options.Create(new SqlOptions { ConnectionString = null }));

        var resolution = resolver.Resolve();

        Assert.False(resolution.IsResolved);
        Assert.NotNull(resolution.Error);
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