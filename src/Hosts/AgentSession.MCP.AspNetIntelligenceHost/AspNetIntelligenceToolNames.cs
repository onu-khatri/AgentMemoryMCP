namespace AgentSession.MCP.AspNetIntelligenceHost;

/// <summary>
/// Single source of truth for ASP.NET intelligence tool names, shared by the MCP surface
/// (McpServerTool Name) and the capability registration descriptor.
/// </summary>
public static class AspNetIntelligenceToolNames
{
    // Server & discovery
    public const string GetServerInfo = "get_server_info";
    public const string RefreshDiscoveryCatalog = "refresh_discovery_catalog";

    // API discovery
    public const string ListOpenApiDocuments = "list_openapi_documents";
    public const string SearchApiEndpoints = "search_api_endpoints";
    public const string GetOpenApiSchema = "get_openapi_schema";
    public const string DiffOpenApiRuntimeRoutes = "diff_openapi_runtime_routes";

    // EF & snapshot
    public const string ListDbContexts = "list_dbcontexts";
    public const string SearchEfEntities = "search_ef_entities";
    public const string GetSnapshotInfo = "get_snapshot_info";
    public const string GetSnapshotTableSchema = "get_snapshot_table_schema";

    // Migrations & drift
    public const string ListMigrations = "list_migrations";
    public const string CompareSchemaSources = "compare_schema_sources";

    // API testing
    public const string ExecuteApi = "execute_api";
    public const string ValidateResponseStatus = "validate_response_status";
    public const string GenerateReport = "generate_report";

    // Docker / hosted-app diagnostics
    public const string DockerPs = "docker_ps";
    public const string DockerLogs = "docker_logs";
}
