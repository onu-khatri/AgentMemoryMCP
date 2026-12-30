using System.ComponentModel;
using AgentSession.MCP.Core.Tooling;
using AgentSession.MCP.AspNetIntelligence.Contracts.Testing;
using ModelContextProtocol.Server;

namespace AgentSession.MCP.AspNetIntelligenceHost;

public sealed partial class AspNetIntelligenceTools
{
    [McpServerTool(Name = AspNetIntelligenceToolNames.ExecuteApi, ReadOnly = false, Destructive = true, Idempotent = false, Title = "Execute or preview API call")]
    [Description("Use to preview (dryRun=true) or execute an API call against the target application. GET is read-only and never sends a body; POST/PUT/PATCH require a confirmed test database; DELETE is forbidden by policy. bodyContentType selects application/json (default with body), application/x-www-form-urlencoded, or multipart/form-data and may carry parameters; parts carry name/value/fileName/fileContentType/contentBase64 (fileName and fileContentType are honoured with or without contentBase64; at most 100 parts, 1,048,576-character content limit per part); malformed parts or bodyContentType return invalid_filter. Returns status, request metadata, and a response envelope: json/text return inline, while data/multipart/files/stream are written under the configured McpServer:ResponseOutputDirectory; ResponseBodyBase64 is reserved (always null). Relative routes only.")]
    public Task<ToolResult<ApiExecutionResultDto>> ExecuteApi(
        string method,
        string route,
        string? body = null,
        string? bearerToken = null,
        Dictionary<string, string>? headers = null,
        Dictionary<string, string>? cookies = null,
        bool dryRun = false,
        string? bodyContentType = null,
        IReadOnlyList<ApiRequestPartDto>? parts = null,
        CancellationToken cancellationToken = default) =>
        _testing.ExecuteApi(method, route, body, bearerToken, headers, cookies, dryRun, bodyContentType, parts, cancellationToken);

    [McpServerTool(Name = AspNetIntelligenceToolNames.ValidateResponseStatus, ReadOnly = true, Destructive = false, Idempotent = true, Title = "Validate response status")]
    [Description("Use to validate an actual HTTP status code against the expected status code and get a pass/fail result with an explanatory message. Pure computation; no network access.")]
    public ToolResult<StatusValidationDto> ValidateResponseStatus(int expectedStatus, int actualStatus) => _testing.ValidateResponseStatus(expectedStatus, actualStatus);

    [McpServerTool(Name = AspNetIntelligenceToolNames.GenerateReport, ReadOnly = true, Destructive = false, Idempotent = true, Title = "Generate report")]
    [Description("Use to generate a Markdown report. kind accepts bug, schema_inventory, or endpoint_scenarios. Bug uses findings; endpoint_scenarios uses method, route, and requiredParameters. Pure computation.")]
    public ToolResult<string> GenerateReport(
        string kind,
        IReadOnlyList<BugFindingDto>? findings = null,
        string? method = null,
        string? route = null,
        IReadOnlyList<string>? requiredParameters = null)
    {
        if (!TryParseReportKind(kind, out var parsed))
        {
            return ToolResult<string>.Fail(
                ErrorCodes.InvalidFilter,
                "kind must be bug, schema_inventory, or endpoint_scenarios",
                "reporting");
        }

        return _testing.GenerateReport(parsed, findings, method, route, requiredParameters);
    }

    private static bool TryParseReportKind(string kind, out ReportKind parsed)
    {
        parsed = default;
        if (string.IsNullOrWhiteSpace(kind))
            return false;

        var normalized = kind.Replace("_", string.Empty, StringComparison.Ordinal).Trim().ToLowerInvariant();
        if (normalized == "bug")
        {
            parsed = ReportKind.Bug;
            return true;
        }
        if (normalized == "schemainventory")
        {
            parsed = ReportKind.SchemaInventory;
            return true;
        }
        if (normalized == "endpointscenarios")
        {
            parsed = ReportKind.EndpointScenarios;
            return true;
        }

        return false;
    }
}
