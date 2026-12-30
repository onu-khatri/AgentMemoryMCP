using AgentSession.MCP.Core.Tooling;
using AgentSession.MCP.AspNetIntelligence.Contracts.Testing;

namespace AgentSession.MCP.AspNetIntelligence.Contracts.Capabilities;

public interface IAspNetIntelligenceTestingCapabilities
{
    Task<ToolResult<ApiExecutionResultDto>> ExecuteApi(
        string method,
        string route,
        string? body,
        string? bearerToken,
        Dictionary<string, string>? headers,
        Dictionary<string, string>? cookies,
        bool dryRun,
        string? bodyContentType = null,
        IReadOnlyList<ApiRequestPartDto>? parts = null,
        CancellationToken cancellationToken = default);

    ToolResult<StatusValidationDto> ValidateResponseStatus(int expectedStatus, int actualStatus);

    ToolResult<string> GenerateReport(
        ReportKind kind,
        IReadOnlyList<BugFindingDto>? findings = null,
        string? method = null,
        string? route = null,
        IReadOnlyList<string>? requiredParameters = null);
}
