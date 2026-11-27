using AgentSession.MCP.AspNetIntelligence.Contracts.Api;
using AgentSession.MCP.Core.Tooling;
using AgentSession.MCP.AspNetIntelligence.Contracts.Service;
using AgentSession.MCP.SourceCodeAnalysis.Contracts;

namespace AgentSession.MCP.SourceCodeAnalysis.Contracts.Capabilities;

public interface ISourceCodeAnalysisCapabilities
{
    // ---- Navigation and search ----

    Task<ToolResult<IReadOnlyList<CodeSymbolInfoDto>>> CodeSearch(
        string query, string? kind, string? projectFilter, int limit, int offset, CancellationToken cancellationToken);

    Task<ToolResult<CodeSymbolResultDto>> CodeSymbol(
        string? symbolKey, string? file, int line, bool includeSource, bool includeTests, int limit,
        CancellationToken cancellationToken);

    Task<ToolResult<IReadOnlyList<TextSearchHitDto>>> SearchCodeText(
        string text, string? projectFilter, string? fileFilter, bool caseSensitive, int limit, int offset,
        CancellationToken cancellationToken);

    Task<ToolResult<SolutionOverviewDto>> GetSolutionOverview(
        string? projectFilter, bool includeReadiness, CancellationToken cancellationToken);

    Task<ToolResult<FileContentDto?>> GetFileContent(
        string file, int startLine, int endLine, CancellationToken cancellationToken);

    Task<ToolResult<MethodCallGraphDto>> GetMethodCallGraph(
        string symbolKey, int maxDepth, int limit, string direction, bool includeDataFlow,
        bool includeInterfaceImplementations, CancellationToken cancellationToken);

    // ---- Runtime routes and endpoints ----

    Task<ToolResult<RouteSearchResultDto>> SearchRuntimeRoutes(
        string? query, string? controllerFilter, string? httpMethod, bool includeAuthorization,
        bool groupByController, CancellationToken cancellationToken);

    Task<ToolResult<EndpointExecutionTraceDto>> TraceEndpointExecution(
        string? httpMethod, string? route, string? controller, string? action, int maxDepth,
        bool includeServices, bool includeTables, bool includeDatabase, bool includeAuthorization,
        CancellationToken cancellationToken);

    // ---- DI and persistence ----

    Task<ToolResult<ServiceRegistrationsDto>> GetServiceRegistrations(
        string? serviceFilter, string? implementationFilter, CancellationToken cancellationToken);

    Task<ToolResult<ServiceResolutionDto>> ResolveServiceImplementation(
        string serviceType, CancellationToken cancellationToken);

    Task<ToolResult<DbContextModelDto>> GetDbContextModel(
        string? contextFilter, bool includeMappings, CancellationToken cancellationToken);

    Task<ToolResult<DatabaseOperationsDto>> FindDatabaseOperations(
        string? entityFilter, string? operationFilter, bool includeTests, int limit, int offset,
        CancellationToken cancellationToken);

    // ---- Change impact ----

    Task<ToolResult<ChangeImpactReportDto>> AnalyzeChangeImpact(
        string? symbolKey, string? baseRevision, int maxDepth, bool includeTests,
        bool includeEndpoints, bool includeEntities, int limit, CancellationToken cancellationToken);

    Task<ToolResult<CompilationDiagnosticsDto>> GetCompilationDiagnostics(
        string? projectFilter, bool includeWarnings, int limit, int offset, CancellationToken cancellationToken);

    // ---- Deeper investigation ----

    Task<ToolResult<ExceptionFlowTraceDto>> TraceExceptionFlow(
        string? exceptionType, string? projectFilter, string? fileFilter, int limit, int offset,
        CancellationToken cancellationToken);

    Task<ToolResult<ConfigurationUsageResultDto>> FindConfigurationUsage(
        string? keyFilter, string? projectFilter, bool includeTests, int limit, int offset,
        CancellationToken cancellationToken);

    // ---- Warmup control ----

    Task<ToolResult<WarmupOperationResultDto>> ForceWarmUp(
        bool bypassCooldown, CancellationToken cancellationToken);
}
