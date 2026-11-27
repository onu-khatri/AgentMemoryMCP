using AgentSession.MCP.AgentMemory.DependencyInjection;
using AgentSession.MCP.Hosting;
using AgentSession.MCP.Infrastructure.DependencyInjection;
using AgentSession.MCP.MemoryHost;
using AgentSession.MCP.Protocol.Registration;
using Microsoft.Extensions.DependencyInjection;

await StdioHostLauncher.RunAsync(
    args,
    serviceName: "agent-session-mcp-memory-stdio",
    serviceNamespace: "agent-memory",
    scopes: new HashSet<string>([
        "mcp:agent-memory:read", "mcp:agent-memory:write", "mcp:agent-memory:maintenance"
    ], StringComparer.Ordinal),
    configureServices: (services, configuration) =>
    {
        services.AddAgentSessionInfrastructure(configuration);
        services.AddAgentMemoryModule(configuration);
    },
    configureProtocol: (mcp, _) => mcp
        .WithTools<AgentMemoryTools>()
        .AddProtocolCore(AgentMemoryModuleRegistrationDescriptor.Value.Capabilities));