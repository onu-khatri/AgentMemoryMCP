namespace AgentSession.MCP.AspNetIntelligence.Contracts.Api;

public interface IControllerScanner
{
    IReadOnlyList<RouteEntry> Scan();
}