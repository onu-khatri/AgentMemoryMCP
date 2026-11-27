using AgentSession.MCP.DatabaseQuery.DependencyInjection;
using AgentSession.MCP.DatabaseQueryHost;
using AgentSession.MCP.Hosting;
using AgentSession.MCP.Infrastructure.DependencyInjection;
using AgentSession.MCP.Protocol.Registration;
using Microsoft.Extensions.DependencyInjection;

await StdioHostLauncher.RunAsync(
    args,
    serviceName: "agent-session-mcp-database-query-stdio",
    serviceNamespace: "database-query",
    scopes: new HashSet<string>(["mcp:database-query:read"], StringComparer.Ordinal),
    configureServices: (services, configuration) =>
    {
        services.AddAgentSessionInfrastructure(configuration);
        services.AddDatabaseQueryModule(configuration);
    },
    configureProtocol: (mcp, _) => mcp
        .WithTools<DatabaseQueryTools>()
        .AddProtocolCore(DatabaseQueryModuleRegistrationDescriptor.Value.Capabilities));