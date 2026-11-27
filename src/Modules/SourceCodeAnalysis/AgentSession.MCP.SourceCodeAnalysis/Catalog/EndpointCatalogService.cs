using AgentSession.MCP.AspNetIntelligence.Contracts.Api;
using AgentSession.MCP.SourceCodeAnalysis.Contracts;
using AgentSession.MCP.SourceCodeAnalysis.Roslyn;

namespace AgentSession.MCP.SourceCodeAnalysis.Catalog;

/// <summary>
/// One route catalog for generated and hand-written controllers/minimal APIs, including optional
/// authorization metadata and controller grouping.
/// </summary>
public sealed class EndpointCatalogService(
    IControllerScanner controllerScanner,
    Roslyn.AuthorizationService authorizationService)
{
    private readonly IControllerScanner _controllerScanner = controllerScanner;
    private readonly Roslyn.AuthorizationService _authorizationService = authorizationService;

    public async Task<RouteSearchResultDto> SearchAsync(
        string? query, string? controllerFilter, string? httpMethod, bool includeAuthorization,
        bool groupByController, CancellationToken ct)
    {
        var routes = _controllerScanner.Scan()
            .Where(r => r.Controller.EndsWith("Controller", StringComparison.OrdinalIgnoreCase))
            .Where(r => string.IsNullOrWhiteSpace(query)
                        || r.Route.Contains(query, StringComparison.OrdinalIgnoreCase)
                        || r.Controller.Contains(query, StringComparison.OrdinalIgnoreCase))
            .Where(r => string.IsNullOrWhiteSpace(controllerFilter)
                        || r.Controller.Contains(controllerFilter, StringComparison.OrdinalIgnoreCase))
            .Where(r => string.IsNullOrWhiteSpace(httpMethod)
                        || r.Method.Equals(httpMethod, StringComparison.OrdinalIgnoreCase))
            .ToList();

        var authorization = includeAuthorization
            ? await _authorizationService.GetAuthorizationAsync(null, ct)
            : null;

        var authByKey = authorization?.Endpoints
            .GroupBy(e => $"{e.HttpMethod} {Normalize(e.Route)}", StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase)
            ?? new Dictionary<string, EndpointAuthorizationDto>(StringComparer.OrdinalIgnoreCase);

        var projected = routes.Select(route =>
        {
            authByKey.TryGetValue($"{route.Method} {Normalize(route.Route)}", out var auth);
            return new RouteInfoDto(
                route.Method,
                route.Route,
                route.Controller,
                null,
                null,
                auth?.Authorize ?? route.Authorize,
                auth?.AllowAnonymous ?? route.AllowAnonymous,
                auth?.Policies ?? [],
                auth?.Roles ?? [],
                route.GroupName,
                EvidenceKind.ConfirmedStatic,
                auth?.Note);
        }).OrderBy(r => r.Route, StringComparer.OrdinalIgnoreCase).ToList();

        var controllers = projected
            .GroupBy(r => r.Controller, StringComparer.OrdinalIgnoreCase)
            .Select(g => new ControllerRouteSummaryDto(
                g.Key,
                g.Count(),
                g.Select(r => r.Route).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                null))
            .OrderBy(c => c.Controller, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var warnings = new List<string>();
        if (projected.Count == 0)
            warnings.Add("no routes matched the requested filters");

        if (!groupByController)
            controllers = [];

        return new RouteSearchResultDto(projected, controllers, warnings);
    }

    private static string Normalize(string route) => route.TrimStart('/').TrimEnd('/');
}
