using AgentSession.MCP.AspNetIntelligence.Contracts.Api;
using AgentSession.MCP.AspNetIntelligence.Contracts.Service;
using AgentSession.MCP.AspNetIntelligence.Security;
using AgentSession.MCP.Core.Tooling;
using AgentSession.MCP.SourceCodeAnalysis.Catalog;
using AgentSession.MCP.SourceCodeAnalysis.Contracts;
using AgentSession.MCP.SourceCodeAnalysis.Contracts.Capabilities;
using AgentSession.MCP.SourceCodeAnalysis.Roslyn;

namespace AgentSession.MCP.SourceCodeAnalysis.Capabilities;

internal sealed class SourceCodeAnalysisCapabilities(
    CodeSearchService codeSearch,
    EndpointCatalogService endpointCatalog,
    AuditLogger audit,
    SolutionOverviewService solutionOverview,
    SourceCodeReaderService sourceCodeReader,
    CallGraphService callGraph,
    ServiceRegistrationService serviceRegistration,
    DbContextModelService dbContextModel,
    EndpointTraceService endpointTrace,
    ChangeImpactService changeImpact,
    TestDiscoveryService testDiscovery,
    ExceptionFlowService exceptionFlow,
    ConfigurationUsageService configurationUsage,
    AnalysisReadinessService readiness,
    AnalysisWarmupState warmupState,
    WarmupCoordinator warmupCoordinator) : ISourceCodeAnalysisCapabilities
{
    private readonly AuditLogger _audit = audit;
    private readonly AnalysisWarmupState _warmupState = warmupState;
    private readonly WarmupCoordinator _warmupCoordinator = warmupCoordinator;

    private ToolResult<T>? CheckWarmup<T>(string tool, string source)
    {
        if (_warmupState.TryGetReady(out _))
            return null;
        return ToolResult<T>.Fail(
            AnalysisErrorCodes.AnalysisWarming,
            _warmupState.BuildRetryMessage(tool),
            source,
            "low");
    }

    public async Task<ToolResult<IReadOnlyList<CodeSymbolInfoDto>>> CodeSearch(
        string query, string? kind, string? projectFilter, int limit, int offset, CancellationToken ct)
    {
        _audit.ToolInvoked("code_search", null, didMutate: false);
        if (CheckWarmup<IReadOnlyList<CodeSymbolInfoDto>>("code_search", "roslyn") is { } warming) return warming;
        if (string.IsNullOrWhiteSpace(query))
            return ToolResult<IReadOnlyList<CodeSymbolInfoDto>>.Fail(
                AnalysisErrorCodes.InvalidArgument, "query is required", "roslyn", "low");

        var results = await codeSearch.SearchSymbolsAsync(query, kind, projectFilter, limit, offset, ct);
        var state = await readiness.GetAsync(projectFilter, ct);
        return Result(results, "roslyn", state, results.Count == 0,
            $"no symbol matched '{query}'", sourceId: query);
    }

    public async Task<ToolResult<CodeSymbolResultDto>> CodeSymbol(
        string? symbolKey, string? file, int line, bool includeSource, bool includeTests, int limit,
        CancellationToken ct)
    {
        _audit.ToolInvoked("code_symbol", null, didMutate: false);
        if (CheckWarmup<CodeSymbolResultDto>("code_symbol", "roslyn") is { } warming) return warming;
        if (string.IsNullOrWhiteSpace(symbolKey) && (string.IsNullOrWhiteSpace(file) || line <= 0))
            return ToolResult<CodeSymbolResultDto>.Fail(
                AnalysisErrorCodes.InvalidArgument, "provide symbolKey or file + line", "roslyn", "low");

        var result = await codeSearch.GetSymbolResultAsync(symbolKey, file, line, includeSource, includeTests, limit, ct);
        var state = await readiness.GetAsync(ct);
        if (result.Resolution.Symbol is null)
        {
            var status = result.Resolution.ErrorCode == AnalysisErrorCodes.AmbiguousSymbol
                ? AnalysisStatuses.NotFound
                : AnalysisStatuses.NotFound;
            return ToolResult<CodeSymbolResultDto>.Ok(
                result, "roslyn", sourceId: symbolKey ?? $"{file}:{line}",
                warnings: Merge(state.Warnings, result.Tree.Warnings, result.Resolution.ErrorMessage),
                confidence: "low", status: status, snapshotId: state.SnapshotId);
        }

        return Result(result, "roslyn", state, false, "symbol not found",
            sourceId: result.Tree.Symbol.SymbolKey, extraWarnings: result.Tree.Warnings);
    }

    public async Task<ToolResult<IReadOnlyList<TextSearchHitDto>>> SearchCodeText(
        string text, string? projectFilter, string? fileFilter, bool caseSensitive, int limit, int offset,
        CancellationToken ct)
    {
        _audit.ToolInvoked("search_code_text", null, didMutate: false);
        if (string.IsNullOrEmpty(text))
            return ToolResult<IReadOnlyList<TextSearchHitDto>>.Fail(
                AnalysisErrorCodes.InvalidArgument, "text is required", "source-scan", "low");

        var hits = await sourceCodeReader.SearchCodeTextAsync(text, projectFilter, fileFilter, caseSensitive, limit, offset, ct);
        var state = readiness.GetBasicStatus();
        return Result(hits, "source-scan", state, hits.Count == 0, $"no literal text matched '{text}'");
    }

    public async Task<ToolResult<SolutionOverviewDto>> GetSolutionOverview(
        string? projectFilter, bool includeReadiness, CancellationToken ct)
    {
        _audit.ToolInvoked("get_solution_overview", null, didMutate: false);
        var readinessReady = _warmupState.TryGetReady(out _);
        var readReadiness = includeReadiness && readinessReady;
        var overview = await solutionOverview.GetOverviewAsync(projectFilter, readReadiness, ct);
        var state = overview.Readiness ?? (readReadiness
            ? await readiness.GetAsync(projectFilter, ct)
            : readiness.GetBasicStatus());
        var warnings = new List<string>(overview.Warnings);
        if (includeReadiness && !readinessReady)
            warnings.Add(_warmupState.BuildRetryMessage("readiness"));
        return ToolResult<SolutionOverviewDto>.Ok(
            overview,
            "source-scan",
            warnings: warnings,
            confidence: state.Status == AnalysisStatuses.Ok ? "high" : "low",
            status: state.Status,
            snapshotId: state.SnapshotId);
    }

    public async Task<ToolResult<FileContentDto?>> GetFileContent(
        string file, int startLine, int endLine, CancellationToken ct)
    {
        _audit.ToolInvoked("get_file_content", null, didMutate: false);
        if (CheckWarmup<FileContentDto?>("get_file_content", "source-scan") is { } warming) return warming;
        if (string.IsNullOrWhiteSpace(file))
            return ToolResult<FileContentDto?>.Fail(
                AnalysisErrorCodes.InvalidPath, "file is required", "source-scan", "low");

        var content = await sourceCodeReader.GetFileContentAsync(file, startLine, endLine, ct);
        var state = readiness.GetBasicStatus();
        if (content is null)
            return ToolResult<FileContentDto?>.Fail(
                AnalysisErrorCodes.InvalidPath, $"file '{file}' is not in the loaded solution", "source-scan", "low");

        return ToolResult<FileContentDto?>.Ok(
            content,
            "source-scan",
            sourceId: file,
            truncated: content.Truncated,
            warnings: state.Warnings,
            confidence: state.Status == AnalysisStatuses.Ok ? "high" : "low",
            status: state.Status == AnalysisStatuses.Ok ? AnalysisStatuses.Ok : AnalysisStatuses.Degraded,
            snapshotId: state.SnapshotId);
    }

    public async Task<ToolResult<MethodCallGraphDto>> GetMethodCallGraph(
        string symbolKey, int maxDepth, int limit, string direction, bool includeDataFlow,
        bool includeInterfaceImplementations, CancellationToken ct)
    {
        _audit.ToolInvoked("get_method_call_graph", null, didMutate: false);
        if (CheckWarmup<MethodCallGraphDto>("get_method_call_graph", "roslyn") is { } warming) return warming;
        var graph = await callGraph.GetCallGraphAsync(symbolKey, maxDepth, limit, direction, includeDataFlow,
            includeInterfaceImplementations, ct);
        var state = await readiness.GetAsync(ct);
        var empty = graph.Nodes.Count == 0;
        var status = empty ? AnalysisStatuses.NotFound : AnalysisStatuses.Ok;
        if (!empty && state.Status != AnalysisStatuses.Ok)
            status = AnalysisStatuses.Degraded;
        return ToolResult<MethodCallGraphDto>.Ok(
            graph, "roslyn", sourceId: symbolKey,
            truncated: graph.Truncated,
            warnings: Merge(state.Warnings, graph.Warnings, empty ? "no call graph nodes were resolved" : null),
            confidence: empty || status == AnalysisStatuses.Degraded ? "low" : "high",
            status: status, snapshotId: state.SnapshotId);
    }

    public async Task<ToolResult<RouteSearchResultDto>> SearchRuntimeRoutes(
        string? query, string? controllerFilter, string? httpMethod, bool includeAuthorization,
        bool groupByController, CancellationToken ct)
    {
        _audit.ToolInvoked("search_runtime_routes", null, didMutate: false);
        var result = await endpointCatalog.SearchAsync(query, controllerFilter, httpMethod,
            includeAuthorization, groupByController, ct);
        var state = readiness.GetBasicStatus();
        return Result(result, "source-scan", state, result.Routes.Count == 0,
            "no routes matched the requested filters");
    }

    public async Task<ToolResult<EndpointExecutionTraceDto>> TraceEndpointExecution(
        string? httpMethod, string? route, string? controller, string? action, int maxDepth,
        bool includeServices, bool includeTables, bool includeDatabase, bool includeAuthorization,
        CancellationToken ct)
    {
        _audit.ToolInvoked("trace_endpoint_execution", null, didMutate: false);
        if (CheckWarmup<EndpointExecutionTraceDto>("trace_endpoint_execution", "roslyn") is { } warming) return warming;
        var result = await endpointTrace.TraceAsync(httpMethod, route, controller, action, maxDepth,
            includeServices, includeTables, includeDatabase, includeAuthorization, ct);
        var state = await readiness.GetAsync(ct);
        var empty = result.Nodes.Count == 0;
        var status = empty ? AnalysisStatuses.NotFound : state.Status == AnalysisStatuses.Ok
            ? AnalysisStatuses.Ok
            : AnalysisStatuses.Degraded;
        return ToolResult<EndpointExecutionTraceDto>.Ok(
            result, "roslyn", sourceId: $"{httpMethod} {route}",
            warnings: Merge(state.Warnings, result.Warnings, empty ? "no endpoint trace nodes were resolved" : null),
            confidence: empty || status == AnalysisStatuses.Degraded ? "low" : "high",
            status: status, snapshotId: state.SnapshotId);
    }

    public async Task<ToolResult<ServiceRegistrationsDto>> GetServiceRegistrations(
        string? serviceFilter, string? implementationFilter, CancellationToken ct)
    {
        _audit.ToolInvoked("get_service_registrations", null, didMutate: false);
        if (CheckWarmup<ServiceRegistrationsDto>("get_service_registrations", "roslyn") is { } warming) return warming;
        var result = await serviceRegistration.GetRegistrationsAsync(serviceFilter, implementationFilter, ct);
        var state = await readiness.GetAsync(ct);
        return Result(result, "roslyn", state, result.Registrations.Count == 0,
            "no service registrations matched the filter");
    }

    public async Task<ToolResult<ServiceResolutionDto>> ResolveServiceImplementation(
        string serviceType, CancellationToken ct)
    {
        _audit.ToolInvoked("resolve_service_implementation", null, didMutate: false);
        if (CheckWarmup<ServiceResolutionDto>("resolve_service_implementation", "roslyn") is { } warming) return warming;
        if (string.IsNullOrWhiteSpace(serviceType))
            return ToolResult<ServiceResolutionDto>.Fail(
                AnalysisErrorCodes.InvalidArgument, "serviceType is required", "roslyn", "low");

        var result = await serviceRegistration.ResolveAsync(serviceType, ct);
        var state = await readiness.GetAsync(ct);
        return Result(result, "roslyn", state, result.Implementations.Count == 0,
            $"no implementation of '{serviceType}' was found", sourceId: serviceType);
    }

    public async Task<ToolResult<DbContextModelDto>> GetDbContextModel(
        string? contextFilter, bool includeMappings, CancellationToken ct)
    {
        _audit.ToolInvoked("get_dbcontext_model", null, didMutate: false);
        if (CheckWarmup<DbContextModelDto>("get_dbcontext_model", "roslyn") is { } warming) return warming;
        var result = await dbContextModel.GetModelAsync(contextFilter, includeMappings, ct);
        var state = await readiness.GetAsync(ct);
        return Result(result, "roslyn", state, result.Contexts.Count == 0,
            "no DbContext classes matched the filter");
    }

    public async Task<ToolResult<DatabaseOperationsDto>> FindDatabaseOperations(
        string? entityFilter, string? operationFilter, bool includeTests, int limit, int offset,
        CancellationToken ct)
    {
        _audit.ToolInvoked("find_database_operations", null, didMutate: false);
        if (CheckWarmup<DatabaseOperationsDto>("find_database_operations", "roslyn") is { } warming) return warming;
        var result = await dbContextModel.FindOperationsAsync(entityFilter, operationFilter, includeTests, limit, offset, ct);
        var filtered = string.IsNullOrWhiteSpace(operationFilter)
            ? result
            : new DatabaseOperationsDto(
                result.Operations.Where(o => o.Operation.Equals(operationFilter, StringComparison.OrdinalIgnoreCase)).ToList(),
                result.Warnings);
        var state = await readiness.GetAsync(ct);
        var partial = filtered.Operations.Any(o => o.Kind == EvidenceKind.Unresolved);
        return Result(filtered, "roslyn", state, filtered.Operations.Count == 0,
            "no database operations matched the filter", partial: partial);
    }

    public async Task<ToolResult<ChangeImpactReportDto>> AnalyzeChangeImpact(
        string? symbolKey, string? baseRevision, int maxDepth, bool includeTests, bool includeEndpoints,
        bool includeEntities, int limit, CancellationToken ct)
    {
        _audit.ToolInvoked("analyze_change_impact", null, didMutate: false);
        if (CheckWarmup<ChangeImpactReportDto>("analyze_change_impact", "git-or-roslyn") is { } warming) return warming;
        if (string.IsNullOrWhiteSpace(symbolKey) && string.IsNullOrWhiteSpace(baseRevision))
            baseRevision = "HEAD";

        var report = await changeImpact.AnalyzeReportAsync(symbolKey, baseRevision, maxDepth, includeTests,
            includeEndpoints, includeEntities, limit, ct);
        var state = await readiness.GetAsync(ct);
        var empty = report.ChangedSymbols.Count == 0 && report.DirectImpacts.Count == 0
                    && report.TransitiveImpacts.Count == 0;
        return Result(report, "git-or-roslyn", state, empty, "no changed symbols or impacts were found",
            sourceId: symbolKey ?? baseRevision);
    }

    public async Task<ToolResult<CompilationDiagnosticsDto>> GetCompilationDiagnostics(
        string? projectFilter, bool includeWarnings, int limit, int offset, CancellationToken ct)
    {
        _audit.ToolInvoked("get_compilation_diagnostics", null, didMutate: false);
        if (CheckWarmup<CompilationDiagnosticsDto>("get_compilation_diagnostics", "roslyn") is { } warming) return warming;
        var result = await testDiscovery.GetDiagnosticsAsync(projectFilter, includeWarnings, limit, offset, ct);
        var state = await readiness.GetAsync(projectFilter, ct);
        var errors = result.Summary?.ErrorCount ?? result.Diagnostics.Count(d => d.Severity == "Error");
        var status = errors > 0 ? AnalysisStatuses.Degraded : state.Status;
        var warnings = new List<string>(state.Warnings);
        if (errors > 0)
            warnings.Add($"{errors} compilation error(s) remain; semantic results may be incomplete");
        return ToolResult<CompilationDiagnosticsDto>.Ok(
            result, "roslyn",
            truncated: result.Diagnostics.Count >= Math.Clamp(limit <= 0 ? 200 : limit, 1, 10000),
            warnings: warnings,
            confidence: errors > 0 ? "low" : "high",
            status: status, snapshotId: state.SnapshotId);
    }

    public async Task<ToolResult<ExceptionFlowTraceDto>> TraceExceptionFlow(
        string? exceptionType, string? projectFilter, string? fileFilter, int limit, int offset,
        CancellationToken ct)
    {
        _audit.ToolInvoked("trace_exception_flow", null, didMutate: false);
        var result = await exceptionFlow.TraceAsync(exceptionType, projectFilter, fileFilter, limit, offset, ct);
        var state = readiness.GetBasicStatus();
        var empty = result.ThrowSites.Count == 0 && result.CatchSites.Count == 0 && result.Handlers.Count == 0;
        return Result(result, "roslyn", state, empty, "no exception flow sites matched the filter");
    }

    public async Task<ToolResult<ConfigurationUsageResultDto>> FindConfigurationUsage(
        string? keyFilter, string? projectFilter, bool includeTests, int limit, int offset,
        CancellationToken ct)
    {
        _audit.ToolInvoked("find_configuration_usage", null, didMutate: false);
        if (CheckWarmup<ConfigurationUsageResultDto>("find_configuration_usage", "roslyn") is { } warming) return warming;
        var result = await configurationUsage.FindUsageAsync(keyFilter, projectFilter, includeTests, limit, offset, ct);
        var state = await readiness.GetAsync(ct);
        return Result(result, "roslyn", state, result.Usages.Count == 0,
            "no configuration usage matched the filter");
    }

    public async Task<ToolResult<WarmupOperationResultDto>> ForceWarmUp(bool bypassCooldown, CancellationToken ct)
    {
        _audit.ToolInvoked("force_warm_up", null, didMutate: true);
        var result = await _warmupCoordinator.ForceAsync(bypassCooldown, ct);
        var status = result.Status is WarmupOperationStatuses.InProgress or WarmupOperationStatuses.Cooldown
            ? AnalysisStatuses.Partial
            : AnalysisStatuses.Ok;
        return ToolResult<WarmupOperationResultDto>.Ok(
            result,
            "warmup",
            sourceId: result.SnapshotId,
            confidence: "high",
            status: status,
            snapshotId: result.SnapshotId);
    }

    private static ToolResult<T> Result<T>(
        T data, string source, AnalysisReadinessDto state, bool empty, string emptyReason,
        string? sourceId = null, bool partial = false, IReadOnlyList<string>? extraWarnings = null)
    {
        var warnings = new List<string>();
        warnings.AddRange(state.Warnings);
        if (extraWarnings is not null)
            warnings.AddRange(extraWarnings);
        if (empty)
            warnings.Add(emptyReason);

        var status = empty
            ? AnalysisStatuses.NotFound
            : state.Status == AnalysisStatuses.Ok && !partial
                ? AnalysisStatuses.Ok
                : AnalysisStatuses.Degraded;
        var confidence = empty || status == AnalysisStatuses.Degraded ? "low" : "high";
        return ToolResult<T>.Ok(data, source, sourceId: sourceId, warnings: warnings.Distinct(StringComparer.Ordinal).ToList(),
            confidence: confidence, status: status, snapshotId: state.SnapshotId);
    }

    private static IReadOnlyList<string> Merge(params object?[] values)
    {
        var result = new List<string>();
        foreach (var value in values)
        {
            switch (value)
            {
                case null:
                    break;
                case string text when !string.IsNullOrWhiteSpace(text):
                    result.Add(text);
                    break;
                case IEnumerable<string> items:
                    result.AddRange(items.Where(i => !string.IsNullOrWhiteSpace(i)));
                    break;
            }
        }
        return result.Distinct(StringComparer.Ordinal).ToList();
    }
}
