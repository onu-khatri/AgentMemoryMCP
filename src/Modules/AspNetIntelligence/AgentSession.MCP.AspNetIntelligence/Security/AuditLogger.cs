using Microsoft.Extensions.Logging;

namespace AgentSession.MCP.AspNetIntelligence.Security;

public sealed class AuditLogger(ILogger<AuditLogger> logger)
{
    private readonly ILogger<AuditLogger> _logger = logger;

    public void ToolInvoked(string toolName, string? databaseIdentity, bool didMutate)
    {
        _logger.LogInformation("MCP tool {ToolName} invoked; database={DatabaseIdentity}; mutate={DidMutate}",
            toolName, databaseIdentity ?? "<none>", didMutate);
    }
}