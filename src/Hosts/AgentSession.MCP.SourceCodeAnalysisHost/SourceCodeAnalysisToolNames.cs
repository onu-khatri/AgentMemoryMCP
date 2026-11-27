namespace AgentSession.MCP.SourceCodeAnalysisHost;

public static class SourceCodeAnalysisToolNames
{
    // Navigation and search
    public const string CodeSearch = "code_search";
    public const string CodeSymbol = "code_symbol";
    public const string GetSolutionOverview = "get_solution_overview";
    public const string GetFileContent = "get_file_content";
    public const string SearchCodeText = "search_code_text";
    public const string GetMethodCallGraph = "get_method_call_graph";

    // Runtime routes and endpoints
    public const string SearchRuntimeRoutes = "search_runtime_routes";
    public const string TraceEndpointExecution = "trace_endpoint_execution";

    // DI and persistence
    public const string GetServiceRegistrations = "get_service_registrations";
    public const string ResolveServiceImplementation = "resolve_service_implementation";
    public const string GetDbContextModel = "get_dbcontext_model";
    public const string FindDatabaseOperations = "find_database_operations";

    // Change impact and verification
    public const string AnalyzeChangeImpact = "analyze_change_impact";
    public const string GetCompilationDiagnostics = "get_compilation_diagnostics";

    // Deeper investigation
    public const string TraceExceptionFlow = "trace_exception_flow";
    public const string FindConfigurationUsage = "find_configuration_usage";

    // Warmup control
    public const string ForceWarmUp = "force_warm_up";
}
