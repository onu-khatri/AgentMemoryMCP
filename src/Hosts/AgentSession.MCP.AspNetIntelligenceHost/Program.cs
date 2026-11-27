using AgentSession.MCP.AspNetIntelligence.DependencyInjection;
using AgentSession.MCP.AspNetIntelligenceHost;
using AgentSession.MCP.Hosting;
using AgentSession.MCP.Infrastructure.DependencyInjection;
using AgentSession.MCP.Protocol.Registration;
using Microsoft.Extensions.DependencyInjection;

await StdioHostLauncher.RunAsync(
    args,
    serviceName: "agent-session-mcp-aspnet-stdio",
    serviceNamespace: "aspnet-intelligence",
    scopes: new HashSet<string>(["mcp:aspnet-intelligence:read", "mcp:aspnet-intelligence:write"], StringComparer.Ordinal),
    configureServices: (services, configuration) =>
    {
        services.AddAgentSessionInfrastructure(configuration);
        services.AddAspNetIntelligenceModule(configuration);
    },
    configureProtocol: (mcp, _) => mcp
        .WithTools<AspNetIntelligenceTools>()
        .AddProtocolCore(AspNetIntelligenceModuleRegistrationDescriptor.Value.Capabilities));
