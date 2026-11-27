using AgentSession.MCP.AspNetIntelligence.Contracts.Api;
using AgentSession.MCP.Core.Tooling;
using AgentSession.MCP.AspNetIntelligence.Contracts.Relational;

namespace AgentSession.MCP.AspNetIntelligence.Contracts.Capabilities;

public interface IAspNetIntelligenceApiCapabilities
{
    Task<ToolResult<IReadOnlyList<string>>> ListOpenApiDocuments(CancellationToken cancellationToken);

    Task<ToolResult<IReadOnlyList<ApiOperationDto>>> SearchApiEndpoints(
        string? query,
        IReadOnlyList<string>? methods,
        string? tag,
        string? controller,
        string? operationId,
        string? method,
        string? route,
        string? document,
        string? patterns,
        int pageSize,
        int page,
        CancellationToken cancellationToken);

    Task<ToolResult<RouteDriftPageDto>> DiffOpenApiRuntimeRoutes(
        string? severity, int offset, int limit, CancellationToken cancellationToken);

    Task<ToolResult<OpenApiSchemaResultDto?>> GetOpenApiSchema(string document, string? name, CancellationToken cancellationToken);
}
