using AgentSession.MCP.AspNetIntelligence.Contracts.Api;
using AgentSession.MCP.SourceCodeAnalysis.Configuration;
using AgentSession.MCP.SourceCodeAnalysis.Contracts;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.Extensions.Options;
using System.Text.RegularExpressions;

namespace AgentSession.MCP.SourceCodeAnalysis.Roslyn;

/// <summary>
/// Combines route discovery, controller/minimal-API handlers, DI resolution, bounded call
/// graph, and database operations into one ordered possible execution-flow graph.
/// </summary>
public sealed class EndpointTraceService(
    SolutionWorkspace workspace,
    IControllerScanner controllerScanner,
    ServiceRegistrationService serviceRegistration,
    DbContextModelService dbContextModel,
    IOptions<EndpointTraceOptions> traceOptions,
    AuthorizationService? authorization = null)
{
    private readonly SolutionWorkspace _workspace = workspace;
    private readonly IControllerScanner _controllerScanner = controllerScanner;
    private readonly ServiceRegistrationService _serviceRegistration = serviceRegistration;
    private readonly DbContextModelService _dbContextModel = dbContextModel;
    private readonly Regex[] _ignorePatterns = ParseIgnorePatterns(traceOptions.Value.IgnorePaths);
    private readonly int _maxNodes = Math.Clamp(traceOptions.Value.MaxNodes, 1, 10000);
    private readonly int _maxEdges = Math.Clamp(traceOptions.Value.MaxEdges, 1, 10000);
    private readonly int _maxDatabaseOperations = Math.Clamp(traceOptions.Value.MaxDatabaseOperations, 0, 1000);
    private readonly int _maxServiceDepth = Math.Clamp(traceOptions.Value.MaxServiceDepth, 0, 10);
    private readonly AuthorizationService? _authorization = authorization;

    public Task<EndpointExecutionTraceDto> TraceAsync(string httpMethod, string route, CancellationToken ct) =>
        TraceAsync(httpMethod, route, controller: null, action: null, maxDepth: 3, includeServices: true,
            includeTables: true, includeDatabase: true, includeAuthorization: true, ct);

    public async Task<EndpointExecutionTraceDto> TraceAsync(
        string? httpMethod, string? route, string? controller, string? action, int maxDepth,
        bool includeServices, bool includeTables, bool includeDatabase, bool includeAuthorization,
        CancellationToken ct)
    {
        var resolvedMethod = string.IsNullOrWhiteSpace(httpMethod) ? "GET" : httpMethod;
        var resolvedRoute = route;

        if (string.IsNullOrWhiteSpace(resolvedRoute) && !string.IsNullOrWhiteSpace(controller))
        {
            var candidates = _controllerScanner.Scan()
                .Where(r => r.Controller.EndsWith("Controller", StringComparison.OrdinalIgnoreCase))
                .Where(r => r.Controller.Equals(controller, StringComparison.OrdinalIgnoreCase))
                .Where(r => string.IsNullOrWhiteSpace(httpMethod)
                            || r.Method.Equals(httpMethod, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (!string.IsNullOrWhiteSpace(action))
            {
                var actionMatch = candidates.FirstOrDefault(r =>
                    r.Route.Contains(action, StringComparison.OrdinalIgnoreCase));
                if (actionMatch is not null)
                    candidates = [actionMatch];
            }

            if (candidates.Count == 1)
                resolvedRoute = candidates[0].Route;
            else if (candidates.Count > 1)
            {
                return new EndpointExecutionTraceDto(
                    resolvedMethod, string.Empty, controller, action, [], [],
                    [$"controller/action matched {candidates.Count} routes; provide httpMethod + route"]);
            }
        }

        if (string.IsNullOrWhiteSpace(resolvedRoute))
        {
            return new EndpointExecutionTraceDto(
                resolvedMethod, string.Empty, controller, action, [], [],
                ["provide route or controller + action"]);
        }

        var result = await TraceCoreAsync(resolvedMethod, resolvedRoute, ct);

        var removed = new HashSet<string>(StringComparer.Ordinal);
        if (!includeServices)
        {
            foreach (var node in result.Nodes.Where(n => n.Kind == "service"))
                removed.Add(node.Id);
        }
        if (!includeTables)
        {
            foreach (var node in result.Nodes.Where(n => n.Kind is "table" or "db-operation"))
                removed.Add(node.Id);
        }
        if (!includeDatabase)
        {
            foreach (var node in result.Nodes.Where(n => n.Kind is "db-operation" or "dbcontext"))
                removed.Add(node.Id);
        }

        var nodes = result.Nodes.Where(n => !removed.Contains(n.Id)).ToList();
        var edges = result.Edges.Where(e => !removed.Contains(e.FromId) && !removed.Contains(e.ToId)).ToList();

        EndpointAuthorizationDto? auth = null;
        if (includeAuthorization && _authorization is not null)
        {
            var authorization = await _authorization.GetAuthorizationAsync(resolvedRoute, ct);
            auth = authorization.Endpoints.FirstOrDefault();
        }

        return result with { Nodes = nodes, Edges = edges, Authorization = auth };
    }

    private async Task<EndpointExecutionTraceDto> TraceCoreAsync(string httpMethod, string route, CancellationToken ct)
    {
        var nodes = new List<ExecutionFlowNodeDto>();
        var edges = new List<ExecutionFlowEdgeDto>();
        var warnings = new List<string>();
        var sliceFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var fileNodes = new Dictionary<string, ExecutionFlowNodeDto>(StringComparer.OrdinalIgnoreCase);
        var visitedServices = new HashSet<string>(StringComparer.Ordinal);

        async Task TraceDependenciesAsync(string serviceType, ExecutionFlowNodeDto parent, int depth, Solution solution)
        {
            if (depth > _maxServiceDepth || IsFull(nodes, edges) || !visitedServices.Add(serviceType))
            {
                return;
            }

            var resolution = await _serviceRegistration.ResolveAsync(serviceType, ct);
            foreach (var impl in resolution.Implementations)
            {
                if (IsFull(nodes, edges))
                {
                    return;
                }

                sliceFiles.Add(impl.File);
                var implNode = AddNode(nodes, "service", impl.ImplementationType, impl.File, impl.Line, impl.Column, impl.Kind);
                edges.Add(new ExecutionFlowEdgeDto(parent.Id, implNode.Id, "injects", EvidenceKind.ConfirmedStatic));
                fileNodes[impl.File] = implNode;

                var implSymbol = await FindTypeSymbolAsync(solution, impl.ImplementationType, ct);
                var ctor = implSymbol?.Constructors.FirstOrDefault(c => !c.IsStatic);
                if (ctor is not null)
                {
                    foreach (var param in ctor.Parameters)
                    {
                        if (IsFull(nodes, edges))
                        {
                            break;
                        }

                        await TraceDependenciesAsync(param.Type.ToDisplayString(), implNode, depth + 1, solution);
                    }
                }
            }
        }

        // 1. Route discovery.
        var routes = _controllerScanner.Scan()
            .Where(r => r.Controller.EndsWith("Controller", StringComparison.OrdinalIgnoreCase))
            .ToList();
        var normalizedRoute = NormalizeRoute(route);
        var match = routes.FirstOrDefault(r =>
            r.Method.Equals(httpMethod, StringComparison.OrdinalIgnoreCase)
            && NormalizeRoute(r.Route).Equals(normalizedRoute, StringComparison.OrdinalIgnoreCase));

        if (match is null)
        {
            // Try minimal API: search source for MapGet/MapPost/etc with the route.
            match = await FindMinimalApiAsync(httpMethod, route, ct);
        }

        if (match is null)
        {
            return new EndpointExecutionTraceDto(httpMethod, route, null, null, [], [],
                [$"no endpoint matching {httpMethod} {route} found"]);
        }

        var endpointNode = AddNode(nodes, "endpoint", $"{match.Method} {match.Route}",
            string.Empty, 0, 0, EvidenceKind.ConfirmedStatic);

        // 2. Resolve the handler and trace its injected services transitively.
        var solution = await _workspace.GetSolutionAsync(ct);
        var serviceRoot = endpointNode;
        var handlerSymbol = await ResolveHandlerAsync(solution, match, ct);
        if (handlerSymbol is not null)
        {
            var handlerNode = AddNode(nodes, "handler", handlerSymbol.ToDisplayString(),
                GetFile(handlerSymbol), GetLine(handlerSymbol), GetColumn(handlerSymbol), EvidenceKind.ConfirmedStatic);
            edges.Add(new ExecutionFlowEdgeDto(endpointNode.Id, handlerNode.Id, "handled-by", EvidenceKind.ConfirmedStatic));
            sliceFiles.Add(GetFile(handlerSymbol));
            fileNodes[GetFile(handlerSymbol)] = handlerNode;
            serviceRoot = handlerNode;

            var controllerType = handlerSymbol.ContainingType;
            var ctor = controllerType?.Constructors.FirstOrDefault(c => !c.IsStatic);
            if (ctor is not null)
            {
                foreach (var param in ctor.Parameters)
                {
                    if (IsFull(nodes, edges))
                    {
                        break;
                    }

                    await TraceDependenciesAsync(param.Type.ToDisplayString(), serviceRoot, 0, solution);
                }
            }
        }

        // 3. Database operations scoped to the confirmed vertical slice.
        var databaseOperations = await _dbContextModel.FindOperationsAsync(null, ct);
        var addedOperations = 0;
        foreach (var op in databaseOperations.Operations)
        {
            if (addedOperations >= _maxDatabaseOperations || IsFull(nodes, edges))
            {
                break;
            }

            if (!sliceFiles.Contains(op.File) || IsIgnored(op.File))
            {
                continue;
            }

            var owner = fileNodes.TryGetValue(op.File, out var fileNode) ? fileNode : serviceRoot;
            var opNode = AddNode(nodes, "db-operation", $"{op.Operation} {op.EntityType}",
                op.File, op.Line, op.Column, EvidenceKind.ConfirmedStatic);
            edges.Add(new ExecutionFlowEdgeDto(owner.Id, opNode.Id, "persists", EvidenceKind.ConfirmedStatic));
            addedOperations++;
        }

        if (IsFull(nodes, edges))
        {
            warnings.Add($"trace truncated at {_maxNodes} nodes / {_maxEdges} edges");
        }

        return new EndpointExecutionTraceDto(
            httpMethod, route, match.Controller, null,
            nodes, edges, warnings);
    }

    private async Task<RouteEntry?> FindMinimalApiAsync(string httpMethod, string route, CancellationToken ct)
    {
        var solution = await _workspace.GetSolutionAsync(ct);
        var verb = httpMethod.ToLowerInvariant() switch
        {
            "get" => "MapGet",
            "post" => "MapPost",
            "put" => "MapPut",
            "patch" => "MapPatch",
            "delete" => "MapDelete",
            _ => null
        };
        if (verb is null)
            return null;

        foreach (var document in solution.Projects.SelectMany(p => p.Documents))
        {
            var root = await document.GetSyntaxRootAsync(ct);
            if (root is null)
                continue;
            foreach (var invocation in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (GetMethodName(invocation) != verb)
                    continue;
                var firstArg = invocation.ArgumentList.Arguments.FirstOrDefault()?.Expression.ToString().Trim('"');
                if (firstArg is not null && firstArg.Equals(route, StringComparison.OrdinalIgnoreCase))
                    return new RouteEntry("MinimalApi", httpMethod.ToUpperInvariant(), route, false, false, null);
            }
        }
        return null;
    }

    private static async Task<ISymbol?> ResolveHandlerAsync(Solution solution, RouteEntry match, CancellationToken ct)
    {
        foreach (var project in solution.Projects)
        {
            var compilation = await project.GetCompilationAsync(ct);
            if (compilation is null)
                continue;
            var controller = compilation.GetSymbolsWithName(n => n == match.Controller, SymbolFilter.Type)
                .OfType<INamedTypeSymbol>().FirstOrDefault();
            if (controller is null)
                continue;
            // Find the action method matching the HTTP verb.
            var verb = match.Method.ToLowerInvariant() switch
            {
                "get" => "HttpGet",
                "post" => "HttpPost",
                "put" => "HttpPut",
                "patch" => "HttpPatch",
                "delete" => "HttpDelete",
                _ => null
            };
            var actionName = match.Route.Split('/', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
            var methods = controller.GetMembers().OfType<IMethodSymbol>().ToList();
            var byAction = methods.FirstOrDefault(m => string.Equals(m.Name, actionName, StringComparison.OrdinalIgnoreCase));
            if (byAction is not null)
                return byAction;
            foreach (var method in methods)
            {
                var hasVerb = verb is null || method.GetAttributes().Any(a => a.AttributeClass?.Name == verb);
                if (hasVerb)
                    return method;
            }
        }

        // Syntax fallback: semantic model can still declare the controller even when a reference
        // in the method body is unresolved.
        foreach (var document in solution.Projects.SelectMany(p => p.Documents))
        {
            var fileName = Path.GetFileName(document.FilePath);
            if (fileName is null || !fileName.StartsWith(match.Controller, StringComparison.OrdinalIgnoreCase))
                continue;
            var root = await document.GetSyntaxRootAsync(ct);
            var model = await document.GetSemanticModelAsync(ct);
            if (root is null || model is null)
                continue;
            var classDecl = root.DescendantNodes().OfType<ClassDeclarationSyntax>()
                .FirstOrDefault(c => c.Identifier.Text == match.Controller);
            if (classDecl is null)
                continue;
            var actionName = match.Route.Split('/', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
            var methodDecl = classDecl.Members.OfType<MethodDeclarationSyntax>()
                .FirstOrDefault(m => string.Equals(m.Identifier.Text, actionName, StringComparison.OrdinalIgnoreCase));
            if (methodDecl is not null && model.GetDeclaredSymbol(methodDecl) is IMethodSymbol methodSymbol)
                return methodSymbol;
        }

        return null;
    }

    private static async Task<INamedTypeSymbol?> FindTypeSymbolAsync(Solution solution, string displayName, CancellationToken ct)
    {
        foreach (var project in solution.Projects)
        {
            var compilation = await project.GetCompilationAsync(ct);
            if (compilation is null)
                continue;
            foreach (var symbol in compilation.GetSymbolsWithName(_ => true, SymbolFilter.Type).OfType<INamedTypeSymbol>())
            {
                if (symbol.ToDisplayString() == displayName)
                    return symbol;
            }
        }
        return null;
    }

    private static ExecutionFlowNodeDto AddNode(
        List<ExecutionFlowNodeDto> nodes, string kind, string displayName,
        string file, int line, int column, EvidenceKind evidence)
    {
        var node = new ExecutionFlowNodeDto($"n{nodes.Count}", kind, displayName, file, line, column, evidence);
        nodes.Add(node);
        return node;
    }

    private bool IsFull(List<ExecutionFlowNodeDto> nodes, List<ExecutionFlowEdgeDto> edges) =>
        nodes.Count >= _maxNodes || edges.Count >= _maxEdges;

    private bool IsIgnored(string path)
    {
        if (_ignorePatterns.Length == 0)
            return false;

        var normalized = path.Replace('\\', '/');
        return _ignorePatterns.Any(pattern => pattern.IsMatch(normalized));
    }

    private static Regex[] ParseIgnorePatterns(string ignorePaths) =>
        (ignorePaths ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(pattern => pattern.Length > 0)
            .Select(GlobToRegex)
            .ToArray();

    private static Regex GlobToRegex(string glob)
    {
        var pattern = "^" + Regex.Escape(glob).Replace("\\*", ".*").Replace("\\?", ".") + "$";
        return new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    private static string GetFile(ISymbol symbol) =>
        symbol.Locations.FirstOrDefault(l => l.IsInSource)?.GetMappedLineSpan().Path ?? string.Empty;

    private static int GetLine(ISymbol symbol) =>
        (symbol.Locations.FirstOrDefault(l => l.IsInSource)?.GetMappedLineSpan().StartLinePosition.Line ?? -1) + 1;

    private static int GetColumn(ISymbol symbol) =>
        (symbol.Locations.FirstOrDefault(l => l.IsInSource)?.GetMappedLineSpan().StartLinePosition.Character ?? -1) + 1;

    private static string? GetMethodName(InvocationExpressionSyntax invocation) =>
        invocation.Expression switch
        {
            MemberAccessExpressionSyntax member => member.Name.Identifier.Text,
            GenericNameSyntax generic => generic.Identifier.Text,
            _ => null
        };

    private static string NormalizeRoute(string route) =>
        route.TrimStart('/').TrimEnd('/');
}