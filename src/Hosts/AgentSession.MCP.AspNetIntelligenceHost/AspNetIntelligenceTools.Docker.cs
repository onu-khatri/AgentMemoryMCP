using System.ComponentModel;
using AgentSession.MCP.Core.Tooling;
using AgentSession.MCP.AspNetIntelligence.Contracts.Service;
using ModelContextProtocol.Server;

namespace AgentSession.MCP.AspNetIntelligenceHost;

public sealed partial class AspNetIntelligenceTools
{
    [McpServerTool(Name = AspNetIntelligenceToolNames.DockerPs, ReadOnly = true, Destructive = false, Idempotent = true, Title = "List docker services")]
    [Description("Use to list the docker-compose services of the hosted application (service/container names and state) for log inspection. Requires Docker:ComposeProjectPath. Read-only; never runs exec/write docker commands.")]
    public Task<ToolResult<IReadOnlyList<DockerContainerDto>>> DockerPs(CancellationToken cancellationToken = default) =>
        _service.DockerPs(cancellationToken);

    [McpServerTool(Name = AspNetIntelligenceToolNames.DockerLogs, ReadOnly = true, Destructive = false, Idempotent = true, Title = "Read docker logs")]
    [Description("Use to read the tail of a hosted app's docker-compose service logs, optionally filtered by a regex `pattern` with `context` lines around each match. Requires Docker:ComposeProjectPath. Read-only; never runs exec/write docker commands.")]
    public Task<ToolResult<DockerLogsResultDto>> DockerLogs(
        string service, int tail = 200, string? pattern = null, int context = 3, string? since = null, CancellationToken cancellationToken = default) =>
        _service.DockerLogs(service, tail, pattern, context, since, cancellationToken);
}