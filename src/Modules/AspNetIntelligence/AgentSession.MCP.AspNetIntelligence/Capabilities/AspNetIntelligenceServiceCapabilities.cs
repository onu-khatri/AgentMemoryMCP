using AgentSession.MCP.AspNetIntelligence.Caching;
using AgentSession.MCP.AspNetIntelligence.Catalog;
using AgentSession.MCP.AspNetIntelligence.Configuration;
using AgentSession.MCP.AspNetIntelligence.Contracts.Capabilities;
using AgentSession.MCP.Core.Tooling;
using AgentSession.MCP.AspNetIntelligence.Contracts.DataAccess;
using AgentSession.MCP.AspNetIntelligence.Contracts.Service;
using AgentSession.MCP.AspNetIntelligence.Docker;
using AgentSession.MCP.AspNetIntelligence.Ef;
using AgentSession.MCP.AspNetIntelligence.Security;
using AgentSession.MCP.DatabaseQuery.Configuration;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.AspNetIntelligence.Capabilities;

internal sealed class ServiceCapabilities(
    IOptions<TargetAppOptions> options,
    IOptions<SqlOptions> sqlOptions,
    IOptions<DockerOptions> dockerOptions,
    SqlConnectionResolver resolver,
    FingerprintStore store,
    OpenApiCatalogReader openApiReader,
    ControllerScanner controllerScanner,
    SnapshotParser snapshotParser,
    MigrationScanner migrationScanner,
    DiscoveryFingerprintRecorder fingerprintRecorder,
    DockerClient dockerClient,
    AuditLogger audit) : IAspNetIntelligenceServiceCapabilities
{
    private static readonly string[] Modules =
        ["openapi", "runtime-routes", "ef-snapshot", "migrations", "drift", "api-testing"];

    private readonly TargetAppOptions _targetOptions = options.Value;
    private readonly SqlConnectionResolver _resolver = resolver;
    private readonly FingerprintStore _store = store;
    private readonly OpenApiCatalogReader _openApiReader = openApiReader;
    private readonly ControllerScanner _controllerScanner = controllerScanner;
    private readonly SnapshotParser _snapshotParser = snapshotParser;
    private readonly MigrationScanner _migrationScanner = migrationScanner;
    private readonly DiscoveryFingerprintRecorder _fingerprintRecorder = fingerprintRecorder;
    private readonly SqlOptions _sqlOptions = sqlOptions.Value;
    private readonly DockerOptions _dockerOptions = dockerOptions.Value;
    private readonly DockerClient _dockerClient = dockerClient;
    private readonly AuditLogger _audit = audit;

    public async Task<ToolResult<ServerInfoDto>> GetServerInfo(CancellationToken ct)
    {
        _audit.ToolInvoked("get_server_info", null, didMutate: false);
        var environment = await BuildEnvironmentWarningsAsync(ct);
        return ToolResult<ServerInfoDto>.Ok(new ServerInfoDto(
            "aspnet-intelligence-mcp",
            "1.0.0",
            Modules,
            environment,
            BuildSecurityPolicy()), "mcp-server", confidence: AspNetIntelligenceConfidence.ForSuccess(environment.Warnings));
    }

    public async Task<ToolResult<DiscoveryRefreshResultDto>> RefreshDiscoveryCatalog(string scope, CancellationToken ct)
    {
        _audit.ToolInvoked("refresh_discovery_catalog", null, didMutate: false);
        var normalized = string.IsNullOrWhiteSpace(scope) ? "all" : scope.Trim().ToLowerInvariant();
        var scopes = normalized == "all"
            ? new[] { "openapi", "runtime-routes", "ef-snapshot", "migrations" }
            : new[] { normalized };

        if (scopes.Any(s => s is not ("openapi" or "runtime-routes" or "ef-snapshot" or "migrations")))
        {
            return ToolResult<DiscoveryRefreshResultDto>.Fail(
                ErrorCodes.InvalidFilter,
                "scope must be openapi, runtime-routes, ef-snapshot, migrations, or all",
                "mcp-server", AspNetIntelligenceConfidence.ForFailure(ErrorCodes.InvalidFilter));
        }

        var prefix = normalized == "all" ? string.Empty : normalized;
        var invalidated = _store.Invalidate(prefix);

        foreach (var current in scopes)
        {
            switch (current)
            {
                case "openapi":
                    var catalog = await _openApiReader.LoadDocumentsAsync(ct);
                    _fingerprintRecorder.RecordOpenApiDocuments(catalog.Documents.Select(d => d.Name));
                    break;
                case "runtime-routes":
                    _fingerprintRecorder.RecordRuntimeRoutes(_controllerScanner.Scan());
                    break;
                case "ef-snapshot":
                    _fingerprintRecorder.RecordSnapshot(_snapshotParser.Parse());
                    break;
                case "migrations":
                    _fingerprintRecorder.RecordMigrations(_migrationScanner.Scan());
                    break;
            }
        }

        return ToolResult<DiscoveryRefreshResultDto>.Ok(
            new DiscoveryRefreshResultDto(normalized, invalidated, _store.Snapshot(), DateTimeOffset.UtcNow),
            "mcp-server", confidence: "medium");
    }

    public async Task<ToolResult<IReadOnlyList<DockerContainerDto>>> DockerPs(CancellationToken ct)
    {
        _audit.ToolInvoked("docker_ps", null, didMutate: false);
        try
        {
            var containers = await _dockerClient.ListContainersAsync(ct);
            return ToolResult<IReadOnlyList<DockerContainerDto>>.Ok(containers, "docker-compose");
        }
        catch (Exception ex)
        {
            return ToolResult<IReadOnlyList<DockerContainerDto>>.Fail(ErrorCodes.SourceUnavailable, ExceptionDetails.Format(ex), "docker-compose", AspNetIntelligenceConfidence.ForFailure(ErrorCodes.SourceUnavailable));
        }
    }

    public async Task<ToolResult<DockerLogsResultDto>> DockerLogs(
        string service, int tail, string? pattern, int context, string? since, CancellationToken ct)
    {
        _audit.ToolInvoked("docker_logs", null, didMutate: false);

        if (string.IsNullOrWhiteSpace(_dockerOptions.ComposeProjectPath))
            return ToolResult<DockerLogsResultDto>.Fail(ErrorCodes.SourceUnavailable,
                "Docker:ComposeProjectPath is not configured. Set it on the aspnet_intel environment.", "docker-compose");

        try
        {
            var result = await _dockerClient.GetLogsAsync(service, tail, pattern, context, since, ct);
            return ToolResult<DockerLogsResultDto>.Ok(result, "docker-compose", truncated: result.Truncated);
        }
        catch (Exception ex)
        {
            return ToolResult<DockerLogsResultDto>.Fail(ErrorCodes.SourceUnavailable, ExceptionDetails.Format(ex), "docker-compose", AspNetIntelligenceConfidence.ForFailure(ErrorCodes.SourceUnavailable));
        }
    }

    private async Task<EnvironmentWarningsDto> BuildEnvironmentWarningsAsync(CancellationToken ct)
    {
        var warnings = new List<string>();

        var appReachable = !string.IsNullOrWhiteSpace(_targetOptions.ExecutionBaseUrl);
        if (!appReachable)
            warnings.Add("TargetApp:ExecutionBaseUrl is not configured; API execution is unavailable.");

        var swaggerReachable = !string.IsNullOrWhiteSpace(_targetOptions.SwaggerBaseUrl);
        if (!swaggerReachable)
            warnings.Add("TargetApp:SwaggerBaseUrl is not configured; Swagger discovery is unavailable.");

        var resolution = _resolver.Resolve();
        var probe = await _resolver.CanConnectAsync(5, ct);
        var sqlReachable = resolution.IsResolved && probe.Reachable;
        if (!sqlReachable)
        {
            var reason = probe.Error is null ? string.Empty : $" Reason: {probe.Error}";
            warnings.Add($"SQL Server is unreachable (no live round-trip); live schema/data verification is unavailable.{reason}");
        }

        var testDbConfirmed = _sqlOptions.TestDatabaseConfirmed;
        if (!testDbConfirmed)
            warnings.Add("Test database not confirmed; mutations and data queries are disabled.");

        return new EnvironmentWarningsDto(appReachable, swaggerReachable, sqlReachable, testDbConfirmed, warnings);
    }

    private static SecurityPolicyDto BuildSecurityPolicy() => new(
        WriteEnabled: true,
        MutationApprovalRequired: false,
        DeleteForbidden: true,
        DdlForbidden: true,
        LoopbackOnly: true,
        NoFreeformSql: true,
        TestDatabaseOnly: true);
}

