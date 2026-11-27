using AgentSession.MCP.AspNetIntelligence.Contracts.Api;
using AgentSession.MCP.Core.Tooling;
using AgentSession.MCP.AspNetIntelligence.Contracts.DataAccess;
using AgentSession.MCP.Core.Relational;
using AgentSession.MCP.AspNetIntelligence.Contracts.Relational;
using AgentSession.MCP.AspNetIntelligence.Contracts.Service;
using AgentSession.MCP.AspNetIntelligence.Contracts.Testing;

namespace AgentSession.MCP.AspNetIntelligence.Catalog;

public sealed class RouteCatalog
{
    public IReadOnlyList<ApiOperationDto> Search(
        IReadOnlyList<ApiOperationDto> operations,
        string? query,
        IReadOnlyList<string>? methods,
        string? controller,
        string? tag,
        int pageSize,
        int page)
    {
        IEnumerable<ApiOperationDto> filtered = operations;

        if (!string.IsNullOrWhiteSpace(query))
        {
            filtered = filtered.Where(o =>
                (o.OperationId?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (o.Route?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        if (methods is { Count: > 0 })
        {
            filtered = filtered.Where(o => methods.Contains(o.Method, StringComparer.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(controller))
        {
            filtered = filtered.Where(o => o.Controller?.Contains(controller, StringComparison.OrdinalIgnoreCase) ?? false);
        }

        if (!string.IsNullOrWhiteSpace(tag))
        {
            filtered = filtered.Where(o => o.Tags.Contains(tag, StringComparer.OrdinalIgnoreCase));
        }

        return filtered
            .OrderBy(o => o.Method)
            .ThenBy(o => o.Route)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToList();
    }

    public IReadOnlyList<ApiOperationDto> ApplyRuntimeMatch(IReadOnlyList<ApiOperationDto> operations, IReadOnlyList<RouteEntry> runtime)
    {
        var runtimeKeys = runtime
            .Select(r => RouteKey.Format(r.Method, r.Route))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return operations
            .Select(o => o with { RuntimeMatched = runtimeKeys.Contains(RouteKey.Format(o.Method, o.Route)) })
            .ToList();
    }

    public IReadOnlyList<DifferenceDto> Diff(IReadOnlyList<ApiOperationDto> openApi, IReadOnlyList<RouteEntry> runtime)
    {
        var openApiRoutes = openApi
            .Select(o => RouteKey.Format(o.Method, o.Route))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var runtimeRoutes = runtime
            .Select(r => RouteKey.Format(r.Method, r.Route))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var differences = new Dictionary<string, DifferenceDto>(StringComparer.OrdinalIgnoreCase);

        foreach (var r in runtime)
        {
            var key = RouteKey.Format(r.Method, r.Route);
            if (!openApiRoutes.Contains(key))
            {
                differences.TryAdd($"undocumented|{key}", new DifferenceDto(
                    "undocumented_endpoint", key, null, "runtime-only",
                    Severity(r.Route), "high",
                    "Route exists in runtime/source controllers but is absent from Swagger.",
                    "Review whether the endpoint should be documented."));
            }
        }

        foreach (var o in openApi)
        {
            var key = RouteKey.Format(o.Method, o.Route);
            if (!runtimeRoutes.Contains(key))
            {
                differences.TryAdd($"stale|{key}", new DifferenceDto(
                    "stale_documented_endpoint", key, "openapi-only", null,
                    Severity(o.Route), "high",
                    "Route is advertised in Swagger but not found in scanned runtime controllers.",
                    "Reconcile the Swagger document with the generated controllers."));
            }
        }

        return differences.Values
            .OrderBy(d => d.Object, StringComparer.Ordinal)
            .ToList();
    }

    public static string Severity(string route)
    {
        if (string.IsNullOrWhiteSpace(route))
        {
            return "review";
        }

        if (route.Contains("/restricted/", StringComparison.OrdinalIgnoreCase) ||
            route.Contains("Restricted", StringComparison.OrdinalIgnoreCase))
        {
            return "info";
        }

        var trimmed = route.TrimEnd('/');
        var lastSegment = trimmed[(trimmed.LastIndexOf('/') + 1)..];

        // Generic CRUD shapes generated for every entity controller.
        if (lastSegment.Equals("List", StringComparison.OrdinalIgnoreCase) ||
            lastSegment.Equals("Find", StringComparison.OrdinalIgnoreCase) ||
            lastSegment.Equals("{id}", StringComparison.OrdinalIgnoreCase))
        {
            return "info";
        }

        // Generated validation controllers mirror the Restricted CRUD surface.
        if (lastSegment.EndsWith("Validation", StringComparison.OrdinalIgnoreCase))
        {
            return "info";
        }

        return "review";
    }
}