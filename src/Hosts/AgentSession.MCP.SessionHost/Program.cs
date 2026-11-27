using AgentSession.MCP.Hosting;
using AgentSession.MCP.Infrastructure.DependencyInjection;
using AgentSession.MCP.Protocol.Registration;
using AgentSession.MCP.Session.DependencyInjection;
using AgentSession.MCP.SessionHost;
using Microsoft.Extensions.DependencyInjection;

await StdioHostLauncher.RunAsync(
    args,
    serviceName: "agent-session-mcp-stdio",
    serviceNamespace: "agent-memory",
    scopes: new HashSet<string>(["mcp:session:read", "mcp:session:write"], StringComparer.Ordinal),
    configureServices: (services, configuration) =>
    {
        services.AddAgentSessionInfrastructure(configuration);
        services.AddAgentSessionModule(configuration);
    },
    configureProtocol: (mcp, _) => mcp
        .WithTools<SessionTools>()
        .AddProtocolCore(SessionModuleRegistrationDescriptor.Value.Capabilities));