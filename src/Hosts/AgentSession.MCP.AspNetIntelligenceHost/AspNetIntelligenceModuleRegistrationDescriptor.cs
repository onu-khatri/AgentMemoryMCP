using AgentSession.MCP.AspNetIntelligence.Contracts.Capabilities;
using AgentSession.MCP.Core.Errors;
using AgentSession.MCP.Core.Execution;
using AgentSession.MCP.Core.Security;

namespace AgentSession.MCP.AspNetIntelligenceHost;

public static class AspNetIntelligenceModuleRegistrationDescriptor
{
    public static ModuleRegistrationDescriptor Value { get; } = new(
        "aspnet-intelligence",
        [
            typeof(IAspNetIntelligenceApiCapabilities),
            typeof(IAspNetIntelligenceSchemaCapabilities),
            typeof(IAspNetIntelligenceServiceCapabilities),
            typeof(IAspNetIntelligenceTestingCapabilities),
        ],
        [
            Capability(AspNetIntelligenceToolNames.GetServerInfo, CapabilityAccess.Read),
            Capability(AspNetIntelligenceToolNames.RefreshDiscoveryCatalog, CapabilityAccess.Read),
            Capability(AspNetIntelligenceToolNames.ListOpenApiDocuments, CapabilityAccess.Read),
            Capability(AspNetIntelligenceToolNames.SearchApiEndpoints, CapabilityAccess.Read),
            Capability(AspNetIntelligenceToolNames.GetOpenApiSchema, CapabilityAccess.Read),
            Capability(AspNetIntelligenceToolNames.DiffOpenApiRuntimeRoutes, CapabilityAccess.Read),
            Capability(AspNetIntelligenceToolNames.ListDbContexts, CapabilityAccess.Read),
            Capability(AspNetIntelligenceToolNames.SearchEfEntities, CapabilityAccess.Read),
            Capability(AspNetIntelligenceToolNames.GetSnapshotInfo, CapabilityAccess.Read),
            Capability(AspNetIntelligenceToolNames.GetSnapshotTableSchema, CapabilityAccess.Read),
            Capability(AspNetIntelligenceToolNames.ListMigrations, CapabilityAccess.Read),
            Capability(AspNetIntelligenceToolNames.CompareSchemaSources, CapabilityAccess.Read),
            Capability(AspNetIntelligenceToolNames.ExecuteApi, CapabilityAccess.Write),
            Capability(AspNetIntelligenceToolNames.ValidateResponseStatus, CapabilityAccess.Read),
            Capability(AspNetIntelligenceToolNames.GenerateReport, CapabilityAccess.Read),
            Capability(AspNetIntelligenceToolNames.DockerPs, CapabilityAccess.Read),
            Capability(AspNetIntelligenceToolNames.DockerLogs, CapabilityAccess.Read),
        ],
        ["target-application", "swagger-documents", "mssql-database", "generated-controllers"],
        Enum.GetValues<ErrorCategory>().ToHashSet(),
        ["module", "operation", "result.category", "dependency"],
        ["unit", "integration", "contract", "architecture", "end-to-end"]);

    private static CapabilityDescriptor Capability(string id, CapabilityAccess access) =>
        new(id, access, new(id, true, new HashSet<string>([Scope(access)], StringComparer.Ordinal), ResourceAccessRequirement.None));

    private static string Scope(CapabilityAccess access) => $"mcp:aspnet-intelligence:{access.ToString().ToLowerInvariant()}";
}
