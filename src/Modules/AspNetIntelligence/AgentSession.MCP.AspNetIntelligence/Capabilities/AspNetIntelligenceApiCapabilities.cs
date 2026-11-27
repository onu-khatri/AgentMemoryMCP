using AgentSession.MCP.AspNetIntelligence.Caching;
using AgentSession.MCP.AspNetIntelligence.Catalog;
using AgentSession.MCP.AspNetIntelligence.Configuration;
using AgentSession.MCP.AspNetIntelligence.Contracts.Api;
using AgentSession.MCP.AspNetIntelligence.Contracts.Capabilities;
using AgentSession.MCP.Core.Tooling;
using AgentSession.MCP.Core.Relational;
using AgentSession.MCP.AspNetIntelligence.Contracts.Relational;
using AgentSession.MCP.AspNetIntelligence.Security;
using Microsoft.Extensions.Options;
using McpServerOptions = AgentSession.MCP.AspNetIntelligence.Configuration.McpServerOptions;

namespace AgentSession.MCP.AspNetIntelligence.Capabilities;

internal sealed class ApiCapabilities(
    IOptions<McpServerOptions> serverOptions,
    OpenApiCatalogReader openApiReader,
    ControllerScanner scanner,
    RouteCatalog routeCatalog,
    EndpointPatternMatcher patternMatcher,
    DiscoveryFingerprintRecorder fingerprintRecorder,
    AuditLogger audit) : IAspNetIntelligenceApiCapabilities
{
    private readonly McpServerOptions _limits = serverOptions.Value;
    private readonly EndpointPatternMatcher _patternMatcher = patternMatcher;
    private readonly DiscoveryFingerprintRecorder _fingerprintRecorder = fingerprintRecorder;
    private readonly AuditLogger _audit = audit;

    public async Task<ToolResult<IReadOnlyList<string>>> ListOpenApiDocuments(CancellationToken ct)
    {
        _audit.ToolInvoked("list_openapi_documents", null, didMutate: false);
        var result = await openApiReader.LoadDocumentsAsync(ct);
        var names = result.Documents.Select(d => d.Name).ToList();
        if (names.Count == 0 && result.Errors.Count > 0)
        {
            return ToolResult<IReadOnlyList<string>>.Fail(ErrorCodes.SourceUnavailable, string.Join("; ", result.Errors), "openapi", AspNetIntelligenceConfidence.ForFailure(ErrorCodes.SourceUnavailable));
        }

        _fingerprintRecorder.RecordOpenApiDocuments(names);
        return ToolResult<IReadOnlyList<string>>.Ok(names, "openapi", warnings: result.Errors, confidence: AspNetIntelligenceConfidence.ForSuccess(result.Errors));
    }

    public async Task<ToolResult<IReadOnlyList<ApiOperationDto>>> SearchApiEndpoints(
        string? query = null, IReadOnlyList<string>? methods = null, string? tag = null, string? controller = null,
        string? operationId = null, string? method = null, string? route = null, string? document = null, string? patterns = null,
        int pageSize = 25, int page = 1, CancellationToken ct = default)
    {
        _audit.ToolInvoked("search_api_endpoints", null, didMutate: false);
        var (operations, errors) = await LoadOperationsAsync(ct);
        if (operations.Count == 0 && errors.Count > 0)
        {
            return ToolResult<IReadOnlyList<ApiOperationDto>>.Fail(ErrorCodes.SourceUnavailable, string.Join("; ", errors), "openapi", AspNetIntelligenceConfidence.ForFailure(ErrorCodes.SourceUnavailable));
        }

        if (!string.IsNullOrWhiteSpace(patterns))
        {
            var matches = _patternMatcher.Resolve(patterns, operations);
            return ToolResult<IReadOnlyList<ApiOperationDto>>.Ok(matches, "openapi",
                truncated: matches.Count > _limits.PageSizeMax, warnings: errors);
        }

        if (!string.IsNullOrWhiteSpace(operationId))
        {
            var match = operations.FirstOrDefault(o => o.OperationId.Equals(operationId, StringComparison.OrdinalIgnoreCase));
            return ToolResult<IReadOnlyList<ApiOperationDto>>.Ok(
                match is null ? [] : [match], "openapi", warnings: errors);
        }

        if (!string.IsNullOrWhiteSpace(method) && !string.IsNullOrWhiteSpace(route))
        {
            var match = operations.FirstOrDefault(o =>
                o.Method.Equals(method, StringComparison.OrdinalIgnoreCase) &&
                o.Route.Equals(route, StringComparison.OrdinalIgnoreCase) &&
                (string.IsNullOrWhiteSpace(document) || o.Document.Equals(document, StringComparison.OrdinalIgnoreCase)));
            return ToolResult<IReadOnlyList<ApiOperationDto>>.Ok(
                match is null ? [] : [match], "openapi", warnings: errors);
        }

        var pageSizeClamped = Math.Clamp(pageSize, 1, _limits.PageSizeMax);
        var result = routeCatalog.Search(operations, query, methods, controller, tag, pageSizeClamped, Math.Max(1, page));
        return ToolResult<IReadOnlyList<ApiOperationDto>>.Ok(result, "openapi", warnings: errors, confidence: AspNetIntelligenceConfidence.ForSuccess(errors));
    }

    public async Task<ToolResult<RouteDriftPageDto>> DiffOpenApiRuntimeRoutes(
        string? severity, int offset, int limit, CancellationToken ct)
    {
        _audit.ToolInvoked("diff_openapi_runtime_routes", null, didMutate: false);
        var (operations, routes, errors) = await LoadAsync(ct);
        if (operations.Count == 0 && errors.Count > 0)
        {
            return ToolResult<RouteDriftPageDto>.Fail(ErrorCodes.SourceUnavailable, string.Join("; ", errors), "drift", AspNetIntelligenceConfidence.ForFailure(ErrorCodes.SourceUnavailable));
        }

        var normalizedSeverity = string.IsNullOrWhiteSpace(severity) ? null : severity.Trim().ToLowerInvariant();
        if (normalizedSeverity is not null and not ("info" or "review" or "all"))
        {
            return ToolResult<RouteDriftPageDto>.Fail(
                ErrorCodes.InvalidFilter, "severity must be info, review, or all", "drift",
                AspNetIntelligenceConfidence.ForFailure(ErrorCodes.InvalidFilter));
        }

        var concreteRoutes = routes.Where(IsConcreteRoute).ToList();
        var skippedTemplates = routes
            .Where(r => !IsConcreteRoute(r))
            .Select(r => $"Skipped non-concrete route template {r.Method} {r.Route}.")
            .ToList();
        var warnings = errors.Concat(skippedTemplates).ToList();

        var differences = routeCatalog.Diff(operations, concreteRoutes);
        var filtered = normalizedSeverity is null or "all"
            ? differences
            : differences.Where(d => d.Severity.Equals(normalizedSeverity, StringComparison.OrdinalIgnoreCase)).ToList();

        var pageOffset = Math.Max(0, offset);
        var pageLimit = Math.Clamp(limit, 1, _limits.PageSizeMax);
        var page = filtered.Skip(pageOffset).Take(pageLimit).ToList();
        var hasMore = pageOffset + page.Count < filtered.Count;

        return ToolResult<RouteDriftPageDto>.Ok(
            new RouteDriftPageDto(filtered.Count, pageOffset, pageLimit, normalizedSeverity, page),
            "drift",
            truncated: hasMore,
            nextPageToken: hasMore ? (pageOffset + pageLimit).ToString() : null,
            warnings: warnings,
            confidence: "medium");
    }

    public async Task<ToolResult<OpenApiSchemaResultDto?>> GetOpenApiSchema(string document, string? name, CancellationToken ct = default)
    {
        _audit.ToolInvoked("get_openapi_schema", null, didMutate: false);
        var catalog = await openApiReader.LoadDocumentsAsync(ct);
        var doc = catalog.Documents.FirstOrDefault(d => d.Name.Equals(document, StringComparison.OrdinalIgnoreCase));
        if (doc is null)
        {
            if (catalog.Documents.Count == 0 && catalog.Errors.Count > 0)
            {
                return ToolResult<OpenApiSchemaResultDto?>.Fail(ErrorCodes.SourceUnavailable, string.Join("; ", catalog.Errors), "openapi", AspNetIntelligenceConfidence.ForFailure(ErrorCodes.SourceUnavailable));
            }

            return ToolResult<OpenApiSchemaResultDto?>.Fail(ErrorCodes.NotFound, $"document '{document}' not found", "openapi", AspNetIntelligenceConfidence.ForFailure(ErrorCodes.NotFound));
        }

        var names = CollectSchemaNames(doc.Document).ToList();
        if (string.IsNullOrWhiteSpace(name))
        {
            var warnings = catalog.Errors.ToList();
            if (names.Count == 0)
                warnings.Add($"document '{document}' exposes no discoverable component schema names; responses may be inlined.");
            return ToolResult<OpenApiSchemaResultDto?>.Ok(
                new OpenApiSchemaResultDto(names, null, InlineSchemasOnly: names.Count == 0),
                "openapi", warnings: warnings, confidence: AspNetIntelligenceConfidence.ForSuccess(warnings));
        }

        var schemaEntryKey = (string?)null;
        Microsoft.OpenApi.Models.OpenApiSchema? schema = null;
        if (doc.Document.Components?.Schemas is { } schemas)
        {
            foreach (var entry in schemas)
            {
                if (entry.Key.Equals(name, StringComparison.OrdinalIgnoreCase))
                {
                    schemaEntryKey = entry.Key;
                    schema = entry.Value;
                    break;
                }
            }
        }

        if (schema is null || schemaEntryKey is null)
        {
            return ToolResult<OpenApiSchemaResultDto?>.Fail(
                ErrorCodes.NotFound,
                $"schema '{name}' not found in document '{document}'",
                "openapi", AspNetIntelligenceConfidence.ForFailure(ErrorCodes.NotFound));
        }

        var properties = schema.Properties
            .Select(p => new SchemaPropertyDto(p.Key, p.Value.Type, p.Value.Format)).ToList();
        var resolved = new SchemaInfoDto(schemaEntryKey, schema.Type, schema.Reference?.Id, properties);
        return ToolResult<OpenApiSchemaResultDto?>.Ok(
            new OpenApiSchemaResultDto(names, resolved, InlineSchemasOnly: false),
            "openapi", warnings: catalog.Errors, confidence: AspNetIntelligenceConfidence.ForSuccess(catalog.Errors));
    }

    private static bool IsConcreteRoute(RouteEntry route) =>
        !string.IsNullOrWhiteSpace(route.Route) &&
        !route.Route.Contains('[', StringComparison.Ordinal) &&
        !route.Route.Contains(']', StringComparison.Ordinal);

    private static IEnumerable<string> CollectSchemaNames(Microsoft.OpenApi.Models.OpenApiDocument document)
    {
        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var key in document.Components?.Schemas.Keys ?? [])
            names.Add(key);

        foreach (var path in document.Paths.Values)
        {
            foreach (var operation in path.Operations.Values)
            {
                foreach (var parameter in operation.Parameters ?? [])
                {
                    if (parameter.Schema?.Reference?.Id is { } parameterRef)
                        names.Add(parameterRef);
                }

                foreach (var content in operation.RequestBody?.Content.Values ?? [])
                {
                    if (content.Schema?.Reference?.Id is { } requestRef)
                        names.Add(requestRef);
                }

                foreach (var response in operation.Responses?.Values ?? Enumerable.Empty<Microsoft.OpenApi.Models.OpenApiResponse>())
                {
                    foreach (var content in response.Content?.Values ?? [])
                    {
                        if (content.Schema?.Reference?.Id is { } responseRef)
                            names.Add(responseRef);
                    }
                }
            }
        }

        return names;
    }

    private async Task<(IReadOnlyList<ApiOperationDto> Operations, IReadOnlyList<string> Errors)> LoadOperationsAsync(CancellationToken ct)
    {
        var (operations, _, errors) = await LoadAsync(ct);
        return (operations, errors);
    }

    private async Task<(IReadOnlyList<ApiOperationDto> Operations, IReadOnlyList<RouteEntry> Routes, IReadOnlyList<string> Errors)> LoadAsync(CancellationToken ct)
    {
        var catalog = await openApiReader.LoadDocumentsAsync(ct);
        var routes = scanner.Scan();
        var concreteRoutes = routes.Where(IsConcreteRoute).ToList();
        var runtimeKeys = concreteRoutes
            .Select(r => RouteKey.Format(r.Method, r.Route))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var operations = new List<ApiOperationDto>();
        foreach (var doc in catalog.Documents)
        {
            foreach (var path in doc.Document.Paths)
            {
                foreach (var verb in path.Value.Operations)
                {
                    var operation = verb.Value;
                    var method = verb.Key.ToString().ToUpperInvariant();
                    var route = path.Key;
                    operations.Add(new ApiOperationDto(
                        doc.Name,
                        operation.OperationId ?? $"{verb.Key}_{path.Key}",
                        method,
                        route,
                        null, null,
                        (operation.Tags ?? []).Select(t => t.Name).ToList(),
                        (operation.Parameters ?? []).Select(p => new ParameterDto(p.Name, p.In?.ToString() ?? "query", p.Required, p.Schema?.Type)).ToList(),
                        operation.RequestBody is null ? null : new RequestBodyDto(
                            operation.RequestBody.Content.Keys.FirstOrDefault(),
                            operation.RequestBody.Content.Values.FirstOrDefault()?.Schema?.Type,
                            operation.RequestBody.Content.Values.FirstOrDefault()?.Schema?.Reference?.Id),
                        (operation.Responses ?? new()).Select(r =>
                        {
                            var schema = r.Value.Content?.Values.FirstOrDefault()?.Schema;
                            return new ResponseDto(r.Key,
                                (r.Value.Content?.Keys ?? []).ToList(), schema?.Type, schema?.Reference?.Id);
                        }).ToList(),
                        (operation.Security ?? []).SelectMany(s => s.Keys.Select(k => k.Reference?.Id ?? k.Name ?? k.Type.ToString())).ToList(),
                        operation.Deprecated,
                        runtimeKeys.Contains(RouteKey.Format(method, route))));
                }
            }
        }

        _fingerprintRecorder.RecordOpenApiOperations(operations);
        _fingerprintRecorder.RecordRuntimeRoutes(routes);

        return (operations, routes, catalog.Errors);
    }
}


