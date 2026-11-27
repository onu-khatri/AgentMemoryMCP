using System.ComponentModel;
using AgentSession.MCP.AspNetIntelligence.Contracts.Api;
using AgentSession.MCP.Core.Tooling;
using AgentSession.MCP.AspNetIntelligence.Contracts.Relational;
using ModelContextProtocol.Server;

namespace AgentSession.MCP.AspNetIntelligenceHost;

public sealed partial class AspNetIntelligenceTools
{
    [McpServerTool(Name = AspNetIntelligenceToolNames.ListOpenApiDocuments, ReadOnly = true, Destructive = false, Idempotent = true, Title = "List OpenAPI documents")]
    [Description("Use to list the Swagger/OpenAPI document names (groups, e.g. Loan/CreditLine/LobEntity) discoverable from the target application. Use first to learn which documents search_api_endpoints and get_openapi_schema can query. Read-only.")]
    public Task<ToolResult<IReadOnlyList<string>>> ListOpenApiDocuments(CancellationToken cancellationToken = default) =>
        _api.ListOpenApiDocuments(cancellationToken);

    [McpServerTool(Name = AspNetIntelligenceToolNames.SearchApiEndpoints, ReadOnly = true, Destructive = false, Idempotent = true, Title = "Search and resolve API endpoints")]
    [Description("Use to search Swagger endpoints by query/method/tag/controller, resolve exact lookups by operationId or method+route, or resolve wildcard patterns. Precedence: patterns, then operationId, then method+route, then search. Returns a list with zero or one item for exact lookups. Read-only.")]
    public Task<ToolResult<IReadOnlyList<ApiOperationDto>>> SearchApiEndpoints(
        string? query = null,
        IReadOnlyList<string>? methods = null,
        string? tag = null,
        string? controller = null,
        string? operationId = null,
        string? method = null,
        string? route = null,
        string? document = null,
        string? patterns = null,
        int pageSize = 25,
        int page = 1,
        CancellationToken cancellationToken = default) =>
        _api.SearchApiEndpoints(query, methods, tag, controller, operationId, method, route, document, patterns, pageSize, page, cancellationToken);

    [McpServerTool(Name = AspNetIntelligenceToolNames.GetOpenApiSchema, ReadOnly = true, Destructive = false, Idempotent = true, Title = "Resolve or list OpenAPI schemas")]
    [Description("Use to discover component schema names (omit name) or resolve a named OpenAPI schema (name, type, reference, properties) within a Swagger document. Do not use to search endpoints; use search_api_endpoints. Read-only.")]
    public Task<ToolResult<OpenApiSchemaResultDto?>> GetOpenApiSchema(string document, string? name = null, CancellationToken cancellationToken = default) =>
        _api.GetOpenApiSchema(document, name, cancellationToken);

    [McpServerTool(Name = AspNetIntelligenceToolNames.DiffOpenApiRuntimeRoutes, ReadOnly = true, Destructive = false, Idempotent = true, Title = "Diff Swagger vs runtime routes")]
    [Description("Use to find drift between Swagger-documented endpoints and runtime controller routes, returning reason-coded differences (undocumented_endpoint vs stale_documented_endpoint). Optional severity is info or review; offset/limit page the sorted result. Generic /restricted CRUD routes are info; hand-written controllers are review. Read-only.")]
    public Task<ToolResult<RouteDriftPageDto>> DiffOpenApiRuntimeRoutes(
        string? severity = null, int offset = 0, int limit = 100, CancellationToken cancellationToken = default) =>
        _api.DiffOpenApiRuntimeRoutes(severity, offset, limit, cancellationToken);
}
