using System.ComponentModel;
using AgentSession.MCP.AspNetIntelligence.Contracts.Api;
using AgentSession.MCP.AspNetIntelligence.Contracts.Service;
using AgentSession.MCP.Core.Tooling;
using AgentSession.MCP.SourceCodeAnalysis.Contracts;
using AgentSession.MCP.SourceCodeAnalysis.Contracts.Capabilities;
using ModelContextProtocol.Server;

namespace AgentSession.MCP.SourceCodeAnalysisHost;

public sealed partial class SourceCodeAnalysisTools(ISourceCodeAnalysisCapabilities capabilities)
{
    [McpServerTool(Name = SourceCodeAnalysisToolNames.GetSolutionOverview, ReadOnly = true, Destructive = false, Idempotent = true, Title = "Solution overview and readiness")]
    [Description("Use first to orient in the loaded solution and decide whether semantic tools are trustworthy. Returns projects, target frameworks, project references, snapshot id, and readiness (ok/degraded/unavailable) with reasons. Do not use to read source; use code_search or get_file_content.")]
    public Task<ToolResult<SolutionOverviewDto>> GetSolutionOverview(
        string? projectFilter = null, bool includeReadiness = false, CancellationToken cancellationToken = default) =>
        capabilities.GetSolutionOverview(projectFilter, includeReadiness, cancellationToken);

    [McpServerTool(Name = SourceCodeAnalysisToolNames.GetFileContent, ReadOnly = true, Destructive = false, Idempotent = true, Title = "Read a file line range")]
    [Description("Use to read a 1-based inclusive line range from a solution-relative file. Returns totalLines, nextStartLine, sha256, and truncation. Access outside the solution root is rejected. endLine 0 means through end of file. Do not use for symbol lookup; use code_symbol.")]
    public Task<ToolResult<FileContentDto?>> GetFileContent(
        string file, int startLine = 1, int endLine = 0, CancellationToken cancellationToken = default) =>
        capabilities.GetFileContent(file, startLine, endLine, cancellationToken);

    [McpServerTool(Name = SourceCodeAnalysisToolNames.CodeSearch, ReadOnly = true, Destructive = false, Idempotent = true, Title = "Search symbols by name")]
    [Description("Use to find a class, interface, method, property, or field by name across all projects. Returns project, assembly, documentation id, symbol key, file, and line. Supports kind and project filters plus paging. If status is degraded or empty, read the warnings instead of assuming the symbol is absent. For literal text use search_code_text.")]
    public Task<ToolResult<IReadOnlyList<CodeSymbolInfoDto>>> CodeSearch(
        string query, string? kind = "all", string? projectFilter = null, int limit = 50, int offset = 0,
        CancellationToken cancellationToken = default) =>
        capabilities.CodeSearch(query, kind, projectFilter, limit, offset, cancellationToken);

    [McpServerTool(Name = SourceCodeAnalysisToolNames.CodeSymbol, ReadOnly = true, Destructive = false, Idempotent = true, Title = "Resolve and expand one symbol")]
    [Description("Use to resolve one symbol by symbolKey or by file + line and return its declaration, relations, optional source, and optional related tests. Accepts Roslyn documentation ids (M:/T:/P:/F:), fully qualified display signatures, and simple names; ambiguous names return candidate keys. Do not use to search by name; use code_search first.")]
    public Task<ToolResult<CodeSymbolResultDto>> CodeSymbol(
        string? symbolKey = null, string? file = null, int line = 0, bool includeSource = false,
        bool includeTests = false, int limit = 200, CancellationToken cancellationToken = default) =>
        capabilities.CodeSymbol(symbolKey, file, line, includeSource, includeTests, limit, cancellationToken);

    [McpServerTool(Name = SourceCodeAnalysisToolNames.SearchCodeText, ReadOnly = true, Destructive = false, Idempotent = true, Title = "Search literal source text")]
    [Description("Use to search exact text in source bodies, comments, and strings. fileFilter accepts globs (*.cs, **/Controllers/*.cs) or substrings; projectFilter scopes to a project; paging is supported. Returns project and a best-effort symbol key. Empty results include a reason and status. Read-only.")]
    public Task<ToolResult<IReadOnlyList<TextSearchHitDto>>> SearchCodeText(
        string text, string? projectFilter = null, string? fileFilter = null, bool caseSensitive = false,
        int limit = 200, int offset = 0, CancellationToken cancellationToken = default) =>
        capabilities.SearchCodeText(text, projectFilter, fileFilter, caseSensitive, limit, offset, cancellationToken);

    [McpServerTool(Name = SourceCodeAnalysisToolNames.GetMethodCallGraph, ReadOnly = true, Destructive = false, Idempotent = true, Title = "Method call graph and data flow")]
    [Description("Use to map what a method calls or what calls it. direction is outgoing, incoming, or both. Set includeDataFlow for bounded parameter→assignment→return flow in the root method. Interface/virtual targets are marked inferred and unresolved dynamic calls are flagged. Read-only.")]
    public Task<ToolResult<MethodCallGraphDto>> GetMethodCallGraph(
        string symbolKey, int maxDepth = 3, int limit = 200, string direction = "outgoing",
        bool includeDataFlow = false, bool includeInterfaceImplementations = true,
        CancellationToken cancellationToken = default) =>
        capabilities.GetMethodCallGraph(symbolKey, maxDepth, limit, direction, includeDataFlow,
            includeInterfaceImplementations, cancellationToken);

    [McpServerTool(Name = SourceCodeAnalysisToolNames.SearchRuntimeRoutes, ReadOnly = true, Destructive = false, Idempotent = true, Title = "Search runtime routes and authorization")]
    [Description("Use to list concrete controller and minimal-API routes with controller/action, project, authorize, allowAnonymous, policies, and roles. Filters: query, controller, HTTP method; groupByController returns a per-controller summary. Do not use to trace a request; use trace_endpoint_execution.")]
    public Task<ToolResult<RouteSearchResultDto>> SearchRuntimeRoutes(
        string? query = null, string? controllerFilter = null, string? httpMethod = null,
        bool includeAuthorization = true, bool groupByController = false,
        CancellationToken cancellationToken = default) =>
        capabilities.SearchRuntimeRoutes(query, controllerFilter, httpMethod, includeAuthorization,
            groupByController, cancellationToken);

    [McpServerTool(Name = SourceCodeAnalysisToolNames.TraceEndpointExecution, ReadOnly = true, Destructive = false, Idempotent = true, Title = "Trace endpoint execution")]
    [Description("Use for one vertical trace from an endpoint (route or controller/action) through handler, DI services, repositories, entities, and reachable database operations. Toggle services, tables, database, and authorization. Results are a possible static flow, not runtime proof; unresolved branches are marked. Read-only.")]
    public Task<ToolResult<EndpointExecutionTraceDto>> TraceEndpointExecution(
        string? httpMethod = null, string? route = null, string? controller = null, string? action = null,
        int maxDepth = 3, bool includeServices = true, bool includeTables = true,
        bool includeDatabase = true, bool includeAuthorization = true,
        CancellationToken cancellationToken = default) =>
        capabilities.TraceEndpointExecution(httpMethod, route, controller, action, maxDepth,
            includeServices, includeTables, includeDatabase, includeAuthorization, cancellationToken);

    [McpServerTool(Name = SourceCodeAnalysisToolNames.GetServiceRegistrations, ReadOnly = true, Destructive = false, Idempotent = true, Title = "DI registrations")]
    [Description("Use to discover ASP.NET Core IServiceCollection registrations: lifetimes, service/implementation types, project, registration form, and locations. Optional service and implementation filters. Do not assume runtime selection; use resolve_service_implementation for candidates.")]
    public Task<ToolResult<ServiceRegistrationsDto>> GetServiceRegistrations(
        string? serviceFilter = null, string? implementationFilter = null,
        CancellationToken cancellationToken = default) =>
        capabilities.GetServiceRegistrations(serviceFilter, implementationFilter, cancellationToken);

    [McpServerTool(Name = SourceCodeAnalysisToolNames.ResolveServiceImplementation, ReadOnly = true, Destructive = false, Idempotent = true, Title = "Resolve service implementation")]
    [Description("Use to resolve an injected interface or type to concrete implementations and constructor dependencies. Returns candidates and ambiguity; it never invents a runtime selection. Combine with get_service_registrations for the registration lifetime.")]
    public Task<ToolResult<ServiceResolutionDto>> ResolveServiceImplementation(
        string serviceType, CancellationToken cancellationToken = default) =>
        capabilities.ResolveServiceImplementation(serviceType, cancellationToken);

    [McpServerTool(Name = SourceCodeAnalysisToolNames.GetDbContextModel, ReadOnly = true, Destructive = false, Idempotent = true, Title = "EF DbContext model")]
    [Description("Use to discover EF Core DbContext classes, DbSet/IDbSet/Set<T> entities, and statically available table/schema mappings. Unknown mappings are reported explicitly. Optional context filter. Read-only.")]
    public Task<ToolResult<DbContextModelDto>> GetDbContextModel(
        string? contextFilter = null, bool includeMappings = true, CancellationToken cancellationToken = default) =>
        capabilities.GetDbContextModel(contextFilter, includeMappings, cancellationToken);

    [McpServerTool(Name = SourceCodeAnalysisToolNames.FindDatabaseOperations, ReadOnly = true, Destructive = false, Idempotent = true, Title = "Database operations")]
    [Description("Use to find EF read/insert/update/delete/commit operations linked to method, containing type, project, and entity. requires a semantic EF receiver, distinguishes pending changes from committed writes, excludes tests by default, and supports paging.")]
    public Task<ToolResult<DatabaseOperationsDto>> FindDatabaseOperations(
        string? entityFilter = null, string? operationFilter = null, bool includeTests = false,
        int limit = 200, int offset = 0, CancellationToken cancellationToken = default) =>
        capabilities.FindDatabaseOperations(entityFilter, operationFilter, includeTests, limit, offset,
            cancellationToken);

    [McpServerTool(Name = SourceCodeAnalysisToolNames.AnalyzeChangeImpact, ReadOnly = true, Destructive = false, Idempotent = true, Title = "Analyze change impact")]
    [Description("Use to answer what a symbol or local Git change may affect. Pass symbolKey for one symbol or baseRevision for a diff; diff mode returns changed symbols and unmapped files, including untracked files by default. Traverses references, implementations, overrides, callers, endpoints, entities, and tests within limits.")]
    public Task<ToolResult<ChangeImpactReportDto>> AnalyzeChangeImpact(
        string? symbolKey = null, string? baseRevision = null, int maxDepth = 2, bool includeTests = true,
        bool includeEndpoints = true, bool includeEntities = true, int limit = 200,
        CancellationToken cancellationToken = default) =>
        capabilities.AnalyzeChangeImpact(symbolKey, baseRevision, maxDepth, includeTests,
            includeEndpoints, includeEntities, limit, cancellationToken);

    [McpServerTool(Name = SourceCodeAnalysisToolNames.GetCompilationDiagnostics, ReadOnly = true, Destructive = false, Idempotent = true, Title = "Compilation diagnostics")]
    [Description("Use to inspect Roslyn errors/warnings by project without building. Separates infrastructure failures (missing references/restore) from user code, deduplicates, summarizes, and pages. Use this to explain why semantic tools are degraded.")]
    public Task<ToolResult<CompilationDiagnosticsDto>> GetCompilationDiagnostics(
        string? projectFilter = null, bool includeWarnings = false, int limit = 200, int offset = 0,
        CancellationToken cancellationToken = default) =>
        capabilities.GetCompilationDiagnostics(projectFilter, includeWarnings, limit, offset,
            cancellationToken);

    [McpServerTool(Name = SourceCodeAnalysisToolNames.TraceExceptionFlow, ReadOnly = true, Destructive = false, Idempotent = true, Title = "Trace exception flow")]
    [Description("Use to find explicit throw/catch sites and ASP.NET Core exception middleware/handler registrations. Optional exception type, project, and file filters; paging is supported. Results are static evidence, not runtime propagation proof.")]
    public Task<ToolResult<ExceptionFlowTraceDto>> TraceExceptionFlow(
        string? exceptionType = null, string? projectFilter = null, string? fileFilter = null,
        int limit = 200, int offset = 0, CancellationToken cancellationToken = default) =>
        capabilities.TraceExceptionFlow(exceptionType, projectFilter, fileFilter, limit, offset,
            cancellationToken);

    [McpServerTool(Name = SourceCodeAnalysisToolNames.FindConfigurationUsage, ReadOnly = true, Destructive = false, Idempotent = true, Title = "Configuration usage")]
    [Description("Use to locate literal IConfiguration/IOptions reads: GetSection, GetValue, GetConnectionString, Bind, and indexers. Returns key, consuming type/project, and location; never values. Computed keys are warned, tests excluded by default, and results page. Read-only.")]
    public Task<ToolResult<ConfigurationUsageResultDto>> FindConfigurationUsage(
        string? keyFilter = null, string? projectFilter = null, bool includeTests = false,
        int limit = 200, int offset = 0, CancellationToken cancellationToken = default) =>
        capabilities.FindConfigurationUsage(keyFilter, projectFilter, includeTests, limit, offset,
            cancellationToken);

    [McpServerTool(Name = SourceCodeAnalysisToolNames.ForceWarmUp, ReadOnly = false, Destructive = false, Idempotent = true, Title = "Force source snapshot warm-up")]
    [Description("Use to force a one-off snapshot warm-up. Returns immediately with started, in-progress, cooldown, or degraded. A warm-up already running returns in-progress; a completed warm-up inside the cooldown window returns cooldown unless bypassCooldown is true. After warm-up the host releases memory and serves from persisted fragments.")]
    public Task<ToolResult<WarmupOperationResultDto>> ForceWarmUp(
        bool bypassCooldown = false, CancellationToken cancellationToken = default) =>
        capabilities.ForceWarmUp(bypassCooldown, cancellationToken);
}
