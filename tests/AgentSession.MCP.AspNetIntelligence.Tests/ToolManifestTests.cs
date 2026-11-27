using AgentSession.MCP.Core.Tooling;
using AgentSession.MCP.AspNetIntelligenceHost;
using ModelContextProtocol.Server;
using System.Reflection;

namespace AgentSession.MCP.AspNetIntelligence.Tests;

public class ToolManifestTests
{
    private static readonly string[] ExpectedTools =
    [
        "compare_schema_sources", "diff_openapi_runtime_routes", "docker_logs", "docker_ps",
        "execute_api", "generate_report", "get_openapi_schema", "get_server_info",
        "get_snapshot_info", "get_snapshot_table_schema", "list_dbcontexts", "list_migrations",
        "list_openapi_documents", "refresh_discovery_catalog", "search_api_endpoints",
        "search_ef_entities", "validate_response_status"
    ];

    [Fact]
    public void RegistrationDescriptor_ExposesExactly17Capabilities()
    {
        var descriptor = AspNetIntelligenceModuleRegistrationDescriptor.Value;

        Assert.Equal("aspnet-intelligence", descriptor.ModuleId);
        Assert.Equal(17, descriptor.Capabilities.Count);
        Assert.Equal(4, descriptor.CapabilityContracts.Count);
        Assert.Equal(ExpectedTools.OrderBy(x => x, StringComparer.Ordinal),
            descriptor.Capabilities.Select(c => c.OperationId).OrderBy(x => x, StringComparer.Ordinal));
    }

    [Fact]
    public void RegistrationDescriptor_DoesNotExposeMergedAwayTools()
    {
        var ids = AspNetIntelligenceModuleRegistrationDescriptor.Value.Capabilities
            .Select(c => c.OperationId)
            .ToHashSet(StringComparer.Ordinal);

        string[] mergedAway =
        [
            "get_snapshot_status", "get_snapshot_summary", "get_snapshot_fingerprint",
            "list_model_snapshots", "get_mcp_capabilities", "get_agent_environment_warnings",
            "get_security_policy_summary", "get_discovery_fingerprints", "invalidate_metadata_cache",
            "get_api_endpoint_details", "resolve_endpoint_pattern", "build_api_request_preview",
            "execute_api_readonly", "execute_api_mutation", "generate_bug_report",
            "generate_schema_inventory_report", "generate_endpoint_test_scenarios",
            "list_pending_migrations"
        ];

        foreach (var id in mergedAway)
            Assert.DoesNotContain(id, ids);
    }

    [Fact]
    public void ToolSurface_ExposesExactly17McpTools()
    {
        var names = typeof(AspNetIntelligenceTools)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(method => method.GetCustomAttribute<McpServerToolAttribute>() is not null)
            .Select(method => method.GetCustomAttribute<McpServerToolAttribute>()!.Name)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(ExpectedTools.OrderBy(x => x, StringComparer.Ordinal), names);
    }

    [Fact]
    public void RegistrationDescriptor_HasUniqueOperationIds()
    {
        var ids = AspNetIntelligenceModuleRegistrationDescriptor.Value.Capabilities
            .Select(c => c.OperationId)
            .ToList();

        Assert.Equal(ids.Count, ids.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void ToolResult_Ok_CarriesDataAndMetadata()
    {
        var result = ToolResult<string>.Ok("value", "openapi", sourceId: "loan", fingerprint: "fp", warnings: ["w"]);

        Assert.Equal("value", result.Data);
        Assert.Equal("openapi", result.Source);
        Assert.Equal("loan", result.SourceId);
        Assert.Equal("fp", result.Fingerprint);
        Assert.Null(result.Error);
        Assert.Equal(new[] { "w" }, result.Warnings);
    }

    [Fact]
    public void ToolResult_Fail_CarriesError()
    {
        var result = ToolResult<string>.Fail(ErrorCodes.NotFound, "missing", "openapi");

        Assert.Null(result.Data);
        Assert.NotNull(result.Error);
        Assert.Equal(ErrorCodes.NotFound, result.Error.Code);
        Assert.Equal("missing", result.Error.Message);
    }
}