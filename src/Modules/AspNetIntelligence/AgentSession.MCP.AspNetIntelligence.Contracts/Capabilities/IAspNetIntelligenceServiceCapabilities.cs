using AgentSession.MCP.Core.Tooling;
using AgentSession.MCP.AspNetIntelligence.Contracts.DataAccess;
using AgentSession.MCP.AspNetIntelligence.Contracts.Service;

namespace AgentSession.MCP.AspNetIntelligence.Contracts.Capabilities;

public interface IAspNetIntelligenceServiceCapabilities
{
    Task<ToolResult<ServerInfoDto>> GetServerInfo(CancellationToken cancellationToken);

    Task<ToolResult<DiscoveryRefreshResultDto>> RefreshDiscoveryCatalog(string scope, CancellationToken cancellationToken);

    Task<ToolResult<IReadOnlyList<DockerContainerDto>>> DockerPs(CancellationToken cancellationToken);

    Task<ToolResult<DockerLogsResultDto>> DockerLogs(
        string service, int tail, string? pattern, int context, string? since, CancellationToken cancellationToken);
}
