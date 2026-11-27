using AgentSession.MCP.AspNetIntelligence.Contracts.Service;

namespace AgentSession.MCP.SourceCodeAnalysis.Contracts;

/// <summary>
/// Static-analysis confidence classification for a finding. Never describes a possible
/// call path as observed runtime execution.
/// </summary>
public enum EvidenceKind
{
    /// <summary>Directly observed in source (declaration, explicit reference, literal).</summary>
    ConfirmedStatic,

    /// <summary>Derived from static structure (interface/virtual dispatch, DI convention) but not a single proven target.</summary>
    Inferred,

    /// <summary>Could not be resolved (dynamic/reflection, missing symbol, external assembly).</summary>
    Unresolved,
}

/// <summary>Shared source-evidence location: project, file, line/column, and symbol key.</summary>
public sealed record SourceEvidence(
    string Project,
    string File,
    int Line,
    int Column,
    string? SymbolKey,
    EvidenceKind Kind,
    string? Note = null);

/// <summary>A snapshot/version identifier for the loaded analysis context.</summary>
public sealed record AnalysisSnapshotInfo(
    string SnapshotId,
    DateTimeOffset GeneratedAtUtc,
    int ProjectCount,
    int DocumentCount,
    string? SolutionRoot);

/// <summary>A single project in the loaded solution.</summary>
public sealed record ProjectOverviewDto(
    string Name,
    string AssemblyName,
    string OutputType,
    string? TargetFramework,
    string Path,
    IReadOnlyList<string> ProjectReferences);

/// <summary>Solution-level overview returned by <c>get_solution_overview</c>.</summary>
public sealed record SolutionOverviewDto(
    string SolutionPath,
    IReadOnlyList<ProjectOverviewDto> Projects,
    IReadOnlyList<string> Warnings)
{
    public AnalysisReadinessDto? Readiness { get; init; }
}


/// <summary>A source file line range result.</summary>
public sealed record FileContentDto(
    string File,
    int StartLine,
    int EndLine,
    IReadOnlyList<string> Lines,
    bool Truncated,
    string? Note = null)
{
    public int? TotalLines { get; init; }
    public int? NextStartLine { get; init; }
    public string? Sha256 { get; init; }
}

/// <summary>A single literal-text search hit.</summary>
public sealed record TextSearchHitDto(
    string File,
    int Line,
    int Column,
    string LineText,
    string? SymbolKey)
{
    public string? Project { get; init; }
}


/// <summary>A call-graph edge between two symbols.</summary>
public sealed record CallEdgeDto(
    string FromSymbolKey,
    string FromDisplayName,
    string ToSymbolKey,
    string ToDisplayName,
    EvidenceKind Kind,
    string? Note = null);

/// <summary>A node in the method call graph.</summary>
public sealed record CallGraphNodeDto(
    string SymbolKey,
    string DisplayName,
    string File,
    int Line,
    int Column);

/// <summary>Result of <c>get_method_call_graph</c>.</summary>
public sealed record MethodCallGraphDto(
    string RootSymbolKey,
    string RootDisplayName,
    IReadOnlyList<CallGraphNodeDto> Nodes,
    IReadOnlyList<CallEdgeDto> Edges,
    int MaxDepth,
    bool Truncated,
    IReadOnlyList<string> Warnings)
{
    public IReadOnlyList<DataFlowDto> DataFlow { get; init; } = [];
}


// ---- Phase 2: ASP.NET Core and Persistence Intelligence ----

/// <summary>A single DI service registration discovered from source.</summary>
public sealed record ServiceRegistrationDto(
    string ServiceType,
    string? ImplementationType,
    string Lifetime,
    string File,
    int Line,
    int Column,
    EvidenceKind Kind,
    string? Note = null);

/// <summary>Result of <c>get_service_registrations</c>.</summary>
public sealed record ServiceRegistrationsDto(
    IReadOnlyList<ServiceRegistrationDto> Registrations,
    IReadOnlyList<string> Warnings);

/// <summary>A candidate implementation for a resolved service.</summary>
public sealed record ServiceImplementationDto(
    string ImplementationType,
    string File,
    int Line,
    int Column,
    EvidenceKind Kind,
    IReadOnlyList<string> ConstructorDependencies,
    string? Note = null);

/// <summary>Result of <c>resolve_service_implementation</c>.</summary>
public sealed record ServiceResolutionDto(
    string ServiceType,
    IReadOnlyList<ServiceImplementationDto> Implementations,
    IReadOnlyList<string> Warnings);

/// <summary>A DbSet/entity exposed by a DbContext.</summary>
public sealed record DbSetEntityDto(
    string EntityType,
    string PropertyName,
    string? TableName,
    string? Schema,
    EvidenceKind Kind);

/// <summary>A discovered DbContext.</summary>
public sealed record DbContextDto(
    string Name,
    string File,
    int Line,
    int Column,
    IReadOnlyList<DbSetEntityDto> Entities,
    IReadOnlyList<string> Warnings);

/// <summary>Result of <c>get_dbcontext_model</c>.</summary>
public sealed record DbContextModelDto(
    IReadOnlyList<DbContextDto> Contexts,
    IReadOnlyList<string> Warnings);

/// <summary>A single EF database operation (read/insert/update/delete).</summary>
public sealed record DatabaseOperationDto(
    string Operation,
    string EntityType,
    string MethodName,
    string File,
    int Line,
    int Column,
    bool CommitsWrite,
    EvidenceKind Kind,
    string? Note = null);

/// <summary>Result of <c>find_database_operations</c>.</summary>
public sealed record DatabaseOperationsDto(
    IReadOnlyList<DatabaseOperationDto> Operations,
    IReadOnlyList<string> Warnings);

/// <summary>A node in the possible execution-flow graph.</summary>
public sealed record ExecutionFlowNodeDto(
    string Id,
    string Kind,
    string DisplayName,
    string File,
    int Line,
    int Column,
    EvidenceKind Evidence,
    string? Note = null);

/// <summary>An edge in the possible execution-flow graph.</summary>
public sealed record ExecutionFlowEdgeDto(
    string FromId,
    string ToId,
    string Relationship,
    EvidenceKind Kind);

/// <summary>Result of <c>trace_endpoint_execution</c>.</summary>
public sealed record EndpointExecutionTraceDto(
    string HttpMethod,
    string Route,
    string? Controller,
    string? Action,
    IReadOnlyList<ExecutionFlowNodeDto> Nodes,
    IReadOnlyList<ExecutionFlowEdgeDto> Edges,
    IReadOnlyList<string> Warnings)
{
    public EndpointAuthorizationDto? Authorization { get; init; }
}


// ---- Phase 3: Change Impact and Verification ----

/// <summary>A symbol affected by a source change.</summary>
public sealed record ChangedSymbolDto(
    string SymbolKey,
    string DisplayName,
    string Kind,
    string Project,
    string File,
    int Line,
    int Column,
    EvidenceKind Evidence,
    string? Note = null);

/// <summary>Result of <c>get_changed_symbols</c>.</summary>
public sealed record ChangedSymbolsDto(
    string BaseRevision,
    IReadOnlyList<ChangedSymbolDto> Symbols,
    IReadOnlyList<string> UnmappedFiles,
    IReadOnlyList<string> Warnings);

/// <summary>A single impact relationship (direct or transitive).</summary>
public sealed record ImpactDto(
    string SymbolKey,
    string DisplayName,
    string Relationship,
    string File,
    int Line,
    int Column,
    EvidenceKind Evidence,
    int Depth,
    string? Note = null);

/// <summary>Result of <c>analyze_change_impact</c>.</summary>
public sealed record ChangeImpactDto(
    string RootSymbolKey,
    string RootDisplayName,
    IReadOnlyList<ImpactDto> DirectImpacts,
    IReadOnlyList<ImpactDto> TransitiveImpacts,
    IReadOnlyList<string> Warnings);

/// <summary>A candidate test method associated with a symbol.</summary>
public sealed record RelatedTestDto(
    string TestMethod,
    string TestClass,
    string File,
    int Line,
    int Column,
    string Framework,
    EvidenceKind Evidence,
    string? Note = null);

/// <summary>Result of <c>find_tests_for_symbol</c>.</summary>
public sealed record RelatedTestsDto(
    string SymbolKey,
    string SymbolDisplayName,
    IReadOnlyList<RelatedTestDto> Tests,
    IReadOnlyList<string> Warnings);

/// <summary>A single compilation diagnostic.</summary>
public sealed record CompilationDiagnosticDto(
    string Id,
    string Severity,
    string Message,
    string Project,
    string File,
    int Line,
    int Column);

/// <summary>Result of <c>get_compilation_diagnostics</c>.</summary>
public sealed record CompilationDiagnosticsDto(
    IReadOnlyList<CompilationDiagnosticDto> Diagnostics,
    IReadOnlyList<string> Warnings)
{
    public CompilationDiagnosticsSummaryDto? Summary { get; init; }
}


// ---- Phase 4: Deeper Investigation ----

/// <summary>A throw/catch site or exception handler.</summary>
public sealed record ExceptionFlowDto(
    string Kind,
    string ExceptionType,
    string File,
    int Line,
    int Column,
    string? ContainingMethod,
    EvidenceKind Evidence,
    string? Note = null);

/// <summary>Result of <c>trace_exception_flow</c>.</summary>
public sealed record ExceptionFlowTraceDto(
    IReadOnlyList<ExceptionFlowDto> ThrowSites,
    IReadOnlyList<ExceptionFlowDto> CatchSites,
    IReadOnlyList<ExceptionFlowDto> Handlers,
    IReadOnlyList<string> Warnings);

/// <summary>Authorization metadata for an endpoint.</summary>
public sealed record EndpointAuthorizationDto(
    string HttpMethod,
    string Route,
    bool Authorize,
    bool AllowAnonymous,
    IReadOnlyList<string> Policies,
    IReadOnlyList<string> Roles,
    EvidenceKind Evidence,
    string? Note = null);

/// <summary>Result of <c>get_endpoint_authorization</c>.</summary>
public sealed record EndpointAuthorizationResultDto(
    IReadOnlyList<EndpointAuthorizationDto> Endpoints,
    IReadOnlyList<string> Warnings);

/// <summary>A configuration-key usage site.</summary>
public sealed record ConfigurationUsageDto(
    string Key,
    string Kind,
    string File,
    int Line,
    int Column,
    string? ConsumingType,
    EvidenceKind Evidence,
    string? Note = null);

/// <summary>Result of <c>find_configuration_usage</c>.</summary>
public sealed record ConfigurationUsageResultDto(
    IReadOnlyList<ConfigurationUsageDto> Usages,
    IReadOnlyList<string> Warnings);

/// <summary>A data-flow relationship from source to sink within a method.</summary>
public sealed record DataFlowDto(
    string Source,
    string Sink,
    string Relationship,
    string File,
    int Line,
    int Column,
    EvidenceKind Evidence,
    string? Note = null);

/// <summary>Result of <c>trace_method_data_flow</c>.</summary>
public sealed record MethodDataFlowDto(
    string SymbolKey,
    string SymbolDisplayName,
    IReadOnlyList<DataFlowDto> Flows,
    IReadOnlyList<string> Warnings);

// ---- Remediation: readiness, resolution, merged result shapes ----

public static class AnalysisStatuses
{
    public const string Ok = "ok";
    public const string Partial = "partial";
    public const string Degraded = "degraded";
    public const string NotFound = "not-found";
    public const string Unavailable = "unavailable";
    public const string Error = "error";
}

public static class AnalysisErrorCodes
{
    public const string SymbolNotFound = "symbol_not_found";
    public const string AmbiguousSymbol = "ambiguous_symbol";
    public const string InvalidPath = "invalid_path";
    public const string InvalidArgument = "invalid_argument";
    public const string AnalysisDegraded = "analysis_degraded";
    public const string ProjectNotRestored = "project_not_restored";
    public const string GitUnavailable = "git_unavailable";
    public const string NotGitRepository = "not_git_repository";
    public const string InvalidRevision = "invalid_revision";
    public const string AnalysisWarming = "analysis_warming";
}

public sealed record AnalysisReadinessDto(
    string Status,
    string SnapshotId,
    int ProjectCount,
    int DocumentCount,
    int CompilationErrorCount,
    int InfrastructureErrorCount,
    string RestoreStatus,
    string GlobalUsingsStatus,
    IReadOnlyList<string> Warnings);

public sealed record SymbolResolutionDto(
    string Status,
    string MatchedBy,
    CodeSymbolInfoDto? Symbol,
    IReadOnlyList<CodeSymbolInfoDto> Candidates,
    string? ErrorCode,
    string? ErrorMessage);

public sealed record CodeSymbolResultDto(
    CodeSymbolTreeDto Tree,
    SymbolResolutionDto Resolution,
    FileContentDto? Source,
    IReadOnlyList<RelatedTestDto> RelatedTests);

public sealed record ControllerRouteSummaryDto(
    string Controller,
    int ActionCount,
    IReadOnlyList<string> Routes,
    string? Project);

public sealed record RouteInfoDto(
    string HttpMethod,
    string Route,
    string Controller,
    string? Action,
    string? Project,
    bool Authorize,
    bool AllowAnonymous,
    IReadOnlyList<string> Policies,
    IReadOnlyList<string> Roles,
    string? GroupName,
    EvidenceKind Evidence,
    string? Note = null);

public sealed record RouteSearchResultDto(
    IReadOnlyList<RouteInfoDto> Routes,
    IReadOnlyList<ControllerRouteSummaryDto> Controllers,
    IReadOnlyList<string> Warnings);

public sealed record ChangeImpactReportDto(
    string RootSymbolKey,
    string RootDisplayName,
    IReadOnlyList<ChangedSymbolDto> ChangedSymbols,
    IReadOnlyList<ImpactDto> DirectImpacts,
    IReadOnlyList<ImpactDto> TransitiveImpacts,
    IReadOnlyList<string> UnmappedFiles,
    IReadOnlyList<string> Warnings)
{
    public string Summary { get; init; } = string.Empty;
}

public sealed record CompilationDiagnosticsSummaryDto(
    int ErrorCount,
    int WarningCount,
    int InfrastructureErrorCount,
    IReadOnlyDictionary<string, int> ByCode,
    IReadOnlyDictionary<string, int> ByProject);

public static class WarmupOperationStatuses
{
    public const string Started = "started";
    public const string InProgress = "in-progress";
    public const string Cooldown = "cooldown";
    public const string Completed = "completed";
    public const string Skipped = "skipped";
    public const string Degraded = "degraded";
    public const string Disabled = "disabled";
}

/// <summary>Result of a force-warmup request. Never blocks on a long warmup.</summary>
public sealed record WarmupOperationResultDto(
    string Status,
    string SnapshotId,
    DateTimeOffset? WarmupStartedAtUtc,
    DateTimeOffset? WarmupCompletedAtUtc,
    DateTimeOffset? LastCompletedAtUtc,
    DateTimeOffset? NextAllowedAtUtc,
    int RetryAfterSeconds,
    string Message);
