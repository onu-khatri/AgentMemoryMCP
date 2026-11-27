using AgentSession.MCP.AspNetIntelligence.Contracts.Service;

namespace AgentSession.MCP.AspNetIntelligence.Contracts.Api;

public interface IDependencyScanner
{
    DependencyTraceDto TraceEndpointToServices(string controller, string? action = null);

    DependencyTraceDto TraceEndpointToTables(string controller, string? action = null);

    IReadOnlyList<DependencyTraceDto> GetControllerDependencyGraph();
}