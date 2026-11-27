using System.ComponentModel;
using AgentSession.MCP.Core.Tooling;
using AgentSession.MCP.AspNetIntelligence.Contracts.DataAccess;
using AgentSession.MCP.AspNetIntelligence.Contracts.Service;
using ModelContextProtocol.Server;

namespace AgentSession.MCP.AspNetIntelligenceHost;

public sealed partial class AspNetIntelligenceTools
{
    [McpServerTool(Name = AspNetIntelligenceToolNames.GetServerInfo, ReadOnly = true, Destructive = false, Idempotent = true, Title = "Get server info")]
    [Description("Use to read server identity (name, version, modules), environment warnings, and the security policy in one call. Read-only.")]
    public Task<ToolResult<ServerInfoDto>> GetServerInfo(CancellationToken cancellationToken = default) =>
        _service.GetServerInfo(cancellationToken);

    [McpServerTool(Name = AspNetIntelligenceToolNames.RefreshDiscoveryCatalog, ReadOnly = false, Destructive = false, Idempotent = true, Title = "Refresh discovery catalog")]
    [Description("Use to invalidate cached discovery metadata for a scope (openapi, runtime-routes, ef-snapshot, migrations, or all) and report the affected entries and current fingerprints. It changes server-side cache state but does not modify the target app or database.")]
    public Task<ToolResult<DiscoveryRefreshResultDto>> RefreshDiscoveryCatalog(string scope = "all", CancellationToken cancellationToken = default) =>
        _service.RefreshDiscoveryCatalog(scope, cancellationToken);
}
